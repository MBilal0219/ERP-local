using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Products.Catalog;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Variants;
using EAS.PropertyERP.Modules.Stock.Ledger;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Stock.Reports;

/// <summary>
/// Stock by product, store and batch with its value (ERP module 07 step 4), the movements of a product, and the FIFO
/// preview a line uses to show which batches (and costs) it will take. Everything is summed from the stock ledger,
/// in the branches the caller works in.
/// </summary>
public sealed class StockReportService(
    AppDbContext db, IBranchScope branches, CatalogService catalog, ProductService products, StockLedgerWriter ledger, IClock clock)
{
    /// <param name="byStore">One row per product and store; otherwise one row per product.</param>
    public async Task<StockBalanceReport> BalancesAsync(Guid? storeId, ProductType? type, string? search, bool byStore, bool includeZero, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var rows = db.StockLedger.AsNoTracking().Where(l => visible.Contains(l.BranchId));
        if (storeId is { } sid) rows = rows.Where(l => l.StoreId == sid);

        // SQL Server cannot group by a constant: per product, the store column is read as Guid.Empty.
        var keyed = byStore ? rows.Select(l => new { l.ProductId, l.StoreId, l.BatchId, l.VariantId, l.QtyIn, l.QtyOut, l.ValueIn, l.ValueOut })
            : rows.Select(l => new { l.ProductId, StoreId = l.ProductId, l.BatchId, l.VariantId, l.QtyIn, l.QtyOut, l.ValueIn, l.ValueOut });
        var perBatch = await keyed.GroupBy(l => new { l.ProductId, l.StoreId, l.BatchId, l.VariantId })
            .Select(g => new { g.Key.ProductId, g.Key.StoreId, g.Key.VariantId, Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut) })
            .ToListAsync(ct);
        var perVariant = perBatch.GroupBy(x => (x.ProductId, StoreId: byStore ? x.StoreId : Guid.Empty, x.VariantId))
            .Select(g => new { g.Key.ProductId, g.Key.StoreId, g.Key.VariantId, Qty = g.Sum(x => x.Qty), Value = g.Sum(x => x.Value) })
            .ToLookup(x => (x.ProductId, x.StoreId));
        var sums = perBatch.GroupBy(x => (x.ProductId, StoreId: byStore ? x.StoreId : Guid.Empty))
            .Select(g => new { g.Key.ProductId, g.Key.StoreId, Qty = g.Sum(x => x.Qty), Value = g.Sum(x => x.Value) })
            .ToList();
        var openCount = perBatch.Where(x => x.Qty > 0).GroupBy(x => (x.ProductId, StoreId: byStore ? x.StoreId : Guid.Empty)).ToDictionary(g => g.Key, g => g.Count());

        var productIds = sums.Select(s => s.ProductId).Distinct().ToList();
        var productQuery = db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id));
        if (type is { } t) productQuery = productQuery.Where(p => p.Type == t);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            productQuery = productQuery.Where(p => p.Sku.Contains(s) || p.Name.Contains(s) || (p.NameUr != null && p.NameUr.Contains(s))
                                                   || db.ProductVariants.Any(v => v.ProductId == p.Id && v.Sku.Contains(s)));
        }
        var productRows = await (from p in productQuery
                                 join u in db.MeasureUnits on p.BaseUnitId equals u.Id
                                 select new { p.Id, p.Sku, p.Name, p.Type, p.CategoryId, p.ReorderLevel, BaseCode = u.Code }).ToDictionaryAsync(p => p.Id, ct);
        var paths = (await catalog.ListCategoriesAsync(ct)).ToDictionary(c => c.Id, c => c.Path);
        var storeRows = await (from st in db.Stores.AsNoTracking()
                               join b in db.Branches on st.BranchId equals b.Id
                               select new { st.Id, st.Name, Branch = b.Name }).ToDictionaryAsync(x => x.Id, ct);

        var variantInfo = await VariantInfoAsync(productRows.Keys.ToList(), ct);

        var result = sums.Where(s => productRows.ContainsKey(s.ProductId) && (includeZero || s.Qty != 0 || s.Value != 0))
            .Select(s =>
            {
                var p = productRows[s.ProductId];
                var store = byStore ? storeRows.GetValueOrDefault(s.StoreId) : null;
                return new StockBalanceRow(p.Id, p.Sku, p.Name, p.Type, p.CategoryId is { } c ? paths.GetValueOrDefault(c) : null, p.BaseCode,
                    byStore ? s.StoreId : null, store?.Name, store?.Branch, s.Qty, s.Value, s.Qty > 0 ? Math.Round(s.Value / s.Qty, 4) : null,
                    openCount.GetValueOrDefault((s.ProductId, s.StoreId)), p.ReorderLevel, !byStore && p.ReorderLevel is { } r && s.Qty <= r,
                    SplitByVariant(variantInfo, s.ProductId, perVariant[(s.ProductId, s.StoreId)].Select(v => (v.VariantId, v.Qty, v.Value)), includeZero));
            })
            .OrderBy(r => r.Name).ThenBy(r => r.StoreName)
            .ToList();
        return new StockBalanceReport(result, result.Sum(r => r.Value));
    }

    /// <summary>
    /// Stock of each variant of a product (in one store, or every store the caller works in), for the colour × size picker:
    /// every active variant, even at zero, and the default variant when it still holds stock.
    /// </summary>
    public async Task<IReadOnlyList<StockVariantRow>> VariantStockAsync(Guid productId, Guid? storeId, CancellationToken ct = default)
    {
        await products.GetAsync(productId, ct);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var rows = db.StockLedger.AsNoTracking().Where(l => l.ProductId == productId && visible.Contains(l.BranchId));
        if (storeId is { } sid) rows = rows.Where(l => l.StoreId == sid);
        var sums = await rows.GroupBy(l => l.VariantId)
            .Select(g => new { g.Key, Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut) }).ToListAsync(ct);
        var info = await VariantInfoAsync([productId], ct);
        return SplitByVariant(info, productId, sums.Select(x => (x.Key, x.Qty, x.Value)), includeZero: true, always: true);
    }

    private sealed record VariantInfo(Guid Id, Guid ProductId, string Sku, string? Name, bool IsDefault, bool IsActive, int SortOrder);

    private async Task<ILookup<Guid, VariantInfo>> VariantInfoAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        var variants = await db.ProductVariants.AsNoTracking().Where(v => productIds.Contains(v.ProductId))
            .Select(v => new { v.Id, v.ProductId, v.Sku, v.IsDefault, v.IsActive, v.SortOrder }).ToListAsync(ct);
        var labels = await db.VariantLabelsAsync(variants.Select(v => v.Id), ct);
        return variants.Select(v => new VariantInfo(v.Id, v.ProductId, v.Sku, labels[v.Id].Name, v.IsDefault, v.IsActive, v.SortOrder))
            .ToLookup(v => v.ProductId);
    }

    /// <summary>
    /// A product's stock split by variant: empty for a product without colours or sizes (unless <paramref name="always"/>).
    /// Active variants show at zero; the default variant and switched-off ones only while they hold stock.
    /// </summary>
    private static IReadOnlyList<StockVariantRow> SplitByVariant(
        ILookup<Guid, VariantInfo> info, Guid productId, IEnumerable<(Guid VariantId, decimal Qty, decimal Value)> sums, bool includeZero, bool always = false)
    {
        var variants = info[productId].ToList();
        if (!always && !variants.Any(v => !v.IsDefault)) return [];
        var byId = sums.GroupBy(x => x.VariantId).ToDictionary(g => g.Key, g => (Qty: g.Sum(x => x.Qty), Value: g.Sum(x => x.Value)));
        return variants
            .Where(v => byId.TryGetValue(v.Id, out var q) && (q.Qty != 0 || q.Value != 0) || (v.IsActive && !v.IsDefault && includeZero)
                        || (v.IsDefault && variants.Count == 1))
            .OrderBy(v => v.IsDefault ? 1 : 0).ThenBy(v => v.SortOrder)
            .Select(v =>
            {
                var q = byId.GetValueOrDefault(v.Id);
                return new StockVariantRow(v.Id, v.Sku, v.Name, v.IsDefault, v.IsActive, q.Qty, q.Value);
            })
            .ToList();
    }

    /// <summary>A product's batches per store. includeEmpty: also batches used up.</summary>
    public async Task<IReadOnlyList<StockBatchRow>> BatchesAsync(Guid productId, Guid? storeId, bool includeEmpty, CancellationToken ct = default)
    {
        await products.GetAsync(productId, ct);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var rows = db.StockLedger.AsNoTracking().Where(l => l.ProductId == productId && visible.Contains(l.BranchId));
        if (storeId is { } sid) rows = rows.Where(l => l.StoreId == sid);
        var sums = await rows.GroupBy(l => new { l.BatchId, l.StoreId })
            .Select(g => new { g.Key.BatchId, g.Key.StoreId, Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut) })
            .ToListAsync(ct);
        var batchIds = sums.Select(s => s.BatchId).Distinct().ToList();
        var batches = await db.StockBatches.AsNoTracking().Where(b => batchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var sourceNos = await db.StockLedger.AsNoTracking().Where(l => batchIds.Contains(l.BatchId) && l.QtyIn > 0)
            .GroupBy(l => l.BatchId).Select(g => new { g.Key, DocNo = g.OrderBy(l => l.Seq).Select(l => l.DocNo).First() })
            .ToDictionaryAsync(x => x.Key, x => x.DocNo, ct);
        var storeRows = await (from st in db.Stores.AsNoTracking()
                               join b in db.Branches on st.BranchId equals b.Id
                               select new { st.Id, st.Name, Branch = b.Name }).ToDictionaryAsync(x => x.Id, ct);
        var labels = await db.VariantLabelsAsync(batches.Values.Select(b => b.VariantId), ct);

        return sums.Where(s => includeEmpty || s.Qty != 0)
            .Select(s =>
            {
                var b = batches[s.BatchId];
                var st = storeRows[s.StoreId];
                return new StockBatchRow(b.Id, b.BatchNo, b.ReceivedDate, b.SourceType, sourceNos.GetValueOrDefault(b.Id), b.UnitCost, b.LastPurchasePrice, b.QtyIn,
                    s.StoreId, st.Name, st.Branch, s.Qty, s.Value, b.Expiry, b.VariantId, labels.GetValueOrDefault(b.VariantId)?.Name);
            })
            .OrderBy(r => r.ReceivedDate).ThenBy(r => r.BatchNo).ThenBy(r => r.StoreName)
            .ToList();
    }

    /// <summary>Every movement of a product between two dates, with the running balance (the stock card).</summary>
    public async Task<StockMovementReport> MovementsAsync(Guid productId, Guid? storeId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var product = await products.GetAsync(productId, ct);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var rows = db.StockLedger.AsNoTracking().Where(l => l.ProductId == productId && visible.Contains(l.BranchId));
        if (storeId is { } sid) rows = rows.Where(l => l.StoreId == sid);

        decimal openQty = 0, openValue = 0;
        if (from is { } f)
        {
            var before = rows.Where(l => l.Date < f);
            openQty = await before.SumAsync(l => l.QtyIn - l.QtyOut, ct);
            openValue = await before.SumAsync(l => l.ValueIn - l.ValueOut, ct);
            rows = rows.Where(l => l.Date >= f);
        }
        if (to is { } t) rows = rows.Where(l => l.Date <= t);

        var list = await (from l in rows
                          join b in db.StockBatches on l.BatchId equals b.Id
                          join st in db.Stores on l.StoreId equals st.Id
                          orderby l.Date, l.Seq
                          select new { l, b.BatchNo, StoreName = st.Name }).Take(5000).ToListAsync(ct);
        var (qty, value) = (openQty, openValue);
        var result = list.Select(x =>
        {
            qty += x.l.QtyIn - x.l.QtyOut;
            value += x.l.ValueIn - x.l.ValueOut;
            return new StockMovementRow(x.l.Seq, x.l.Date, x.l.DocType, x.l.DocId, x.l.DocNo, x.StoreName, x.BatchNo, x.l.QtyIn, x.l.QtyOut, x.l.UnitCost,
                x.l.ValueIn, x.l.ValueOut, qty, value);
        }).ToList();
        return new StockMovementReport(product.Id, product.Sku, product.Name, product.BaseUnitCode, openQty, openValue, result, qty, value);
    }

    /// <summary>Batches of a product's variant in a store (oldest first) and, for a quantity, the FIFO parts it would take. Null = the default variant.</summary>
    public async Task<StockPickPreview> PickAsync(Guid storeId, Guid productId, Guid? variantId, decimal? baseQty, Guid? batchId, CancellationToken ct = default)
    {
        var store = await db.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == storeId, ct);
        if (store is null || !(await branches.GetAsync(ct)).Allows(store.BranchId))
            throw ProblemException.NotFound(StockErrors.StoreNotFound, "Store not found.");
        await products.GetAsync(productId, ct);
        var batches = await ledger.BalancesAsync(storeId, productId, variantId, ct);
        var available = batches.Sum(b => b.Qty);
        if (baseQty is not { } q || q <= 0) return new StockPickPreview(batches, available, [], 0, null);
        try
        {
            var parts = await ledger.PickAsync(storeId, productId, variantId, q, batchId, ct);
            return new StockPickPreview(batches, available, parts, parts.Sum(p => p.Value), null);
        }
        catch (ProblemException ex) when (ex.Code == StockErrors.Insufficient)
        {
            return new StockPickPreview(batches, available, [], 0, ex.Message);
        }
    }

    /// <summary>
    /// Open stock of dated batches with how long each has left (eas-accounts' BATCH_EXPIRY report): Expired, Near (within
    /// Inventory control's near-expiry days) or Ok; nearest expiry first. A store narrows it; within = only up to that many days.
    /// </summary>
    public async Task<IReadOnlyList<BatchExpiryRow>> ExpiryAsync(Guid? storeId, int? withinDays, CancellationToken ct = default)
    {
        var near = (await db.InventorySettings.AsNoTracking().FirstOrDefaultAsync(ct))?.NearExpiryDays ?? 30;
        var today = Accounts.BusinessDate.Of(clock.UtcNow);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var dated = db.StockBatches.AsNoTracking().Where(b => b.Expiry != null).Select(b => b.Id);
        var rows = db.StockLedger.AsNoTracking().Where(l => visible.Contains(l.BranchId) && dated.Contains(l.BatchId));
        if (storeId is { } sid) rows = rows.Where(l => l.StoreId == sid);
        var sums = await rows.GroupBy(l => new { l.BatchId, l.StoreId })
            .Select(g => new { g.Key.BatchId, g.Key.StoreId, Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut) })
            .Where(x => x.Qty > 0)
            .ToListAsync(ct);
        var batchIds = sums.Select(s => s.BatchId).Distinct().ToList();
        var batches = await db.StockBatches.AsNoTracking().Where(b => batchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var productIds = batches.Values.Select(b => b.ProductId).Distinct().ToList();
        var items = await (from p in db.Products.AsNoTracking()
                           join u in db.MeasureUnits on p.BaseUnitId equals u.Id
                           where productIds.Contains(p.Id)
                           select new { p.Id, p.Sku, p.Name, u.Code }).ToDictionaryAsync(x => x.Id, ct);
        var stores = await db.Stores.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var labels = await db.VariantLabelsAsync(batches.Values.Select(b => b.VariantId), ct);
        return sums.Select(s =>
            {
                var b = batches[s.BatchId];
                var p = items[b.ProductId];
                var days = b.Expiry!.Value.DayNumber - today.DayNumber;
                var status = days < 0 ? "Expired" : days <= near ? "Near" : "Ok";
                return new BatchExpiryRow(b.Id, b.BatchNo, b.ProductId, p.Sku, p.Name, labels.GetValueOrDefault(b.VariantId)?.Name, s.StoreId,
                    stores.GetValueOrDefault(s.StoreId) ?? "", b.MfgDate, b.Expiry.Value, days, status, s.Qty, p.Code, s.Value);
            })
            .Where(r => withinDays is not { } w || r.DaysLeft <= w)
            .OrderBy(r => r.Expiry).ThenBy(r => r.ProductName).ThenBy(r => r.StoreName)
            .ToList();
    }

    /// <summary>The count sheet of a store: every product with stock there, at its book quantity.</summary>
    public async Task<IReadOnlyList<StockBalanceRow>> CountSheetAsync(Guid storeId, CancellationToken ct = default)
    {
        var store = await db.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == storeId, ct);
        if (store is null || !(await branches.GetAsync(ct)).Allows(store.BranchId))
            throw ProblemException.NotFound(StockErrors.StoreNotFound, "Store not found.");
        return (await BalancesAsync(storeId, null, null, byStore: true, includeZero: false, ct)).Rows;
    }
}
