using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Products;
using EAS.PropertyERP.Modules.Products.Variants;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Stock.Ledger;

/// <summary>
/// The only writer of the stock ledger (ERP module 07 steps 2–3). Every document that moves stock (opening, GRN, production,
/// sale, return, transfer, count) calls it inside the transaction that saves the document and posts its voucher, so
/// stock and money never disagree. Receipts create batches; issues take FIFO (oldest batch first) unless a batch is chosen.
/// Stock never goes below zero per batch. Callers check the store (see StoreService.ForWriteAsync).
/// </summary>
public sealed class StockLedgerWriter(AppDbContext db, ITenantContext tenant, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    /// <summary>
    /// Batches of one variant with stock left in a store, in issue order. Null = the default variant. FIFO (oldest received
    /// first); with batch expiry and "nearest expiry first" on, FEFO: dated batches nearest expiry first, then batches
    /// without expiry, expired ones last (eas-accounts' INV_BatchFefo_Allocate).
    /// </summary>
    public async Task<IReadOnlyList<BatchBalance>> BalancesAsync(Guid storeId, Guid productId, Guid? variantId, CancellationToken ct = default)
    {
        var variant = await db.VariantForLineAsync(productId, variantId, ct);
        var sums = await db.StockLedger.AsNoTracking().Where(l => l.StoreId == storeId && l.ProductId == productId && l.VariantId == variant)
            .GroupBy(l => l.BatchId)
            .Select(g => new { BatchId = g.Key, Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut) })
            .Where(x => x.Qty > 0)
            .ToListAsync(ct);
        var ids = sums.Select(s => s.BatchId).ToList();
        var batches = await db.StockBatches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var rules = await ExpiryRulesAsync(ct);
        var today = BusinessDate.Of(clock.UtcNow);
        var rows = sums.Select(s => (s, b: batches[s.BatchId]));
        var ordered = rules.Fefo
            ? rows.OrderBy(x => x.b.Expiry is not { } e ? 2 : e < today ? 3 : 1).ThenBy(x => x.b.Expiry).ThenBy(x => x.b.ReceivedDate)
            : rows.OrderBy(x => 0).ThenBy(x => x.b.ReceivedDate);
        return ordered.ThenBy(x => x.b.CreatedAt).ThenBy(x => x.b.Id)
            .Select(x => new BatchBalance(x.b.Id, x.b.BatchNo, x.b.ReceivedDate, x.b.UnitCost, x.s.Qty, x.s.Value, x.b.Expiry))
            .ToList();
    }

    /// <summary>The batches an issue may take, in order: expired ones are left out while the company blocks them.</summary>
    public async Task<IssuableStock> IssuableAsync(Guid storeId, Guid productId, Guid? variantId, CancellationToken ct = default)
    {
        var all = await BalancesAsync(storeId, productId, variantId, ct);
        if (!(await ExpiryRulesAsync(ct)).Block) return new IssuableStock(all, 0);
        var today = BusinessDate.Of(clock.UtcNow);
        return new IssuableStock(all.Where(b => !(b.Expiry < today)).ToList(), all.Where(b => b.Expiry < today).Sum(b => b.Qty));
    }

    private async Task<(bool Fefo, bool Block)> ExpiryRulesAsync(CancellationToken ct)
    {
        var s = await db.InventorySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new Core.Products.InventorySettings();
        return (s.BatchExpiryEnabled && s.AutoSelectNearestExpiry, s.BatchExpiryEnabled && s.BlockExpiredBatches);
    }

    /// <summary>A service is sold, never stocked: no batch, no ledger row.</summary>
    private async Task EnsureStockedAsync(Guid productId, CancellationToken ct)
    {
        var service = await db.Products.AsNoTracking().Where(p => p.Id == productId && p.Type == Core.Products.ProductType.Service).Select(p => p.Name).FirstOrDefaultAsync(ct);
        if (service is not null) throw ProblemException.BadRequest(StockErrors.DocumentInvalid, $"{service} is a service: it has no stock.");
    }

    /// <summary>What an issue would take, without writing: one part per batch. Throws when the store has too little.</summary>
    public async Task<IReadOnlyList<StockPart>> PickAsync(
        Guid storeId, Guid productId, Guid? variantId, decimal baseQty, Guid? batchId, CancellationToken ct = default, bool allowExpired = false)
    {
        if (baseQty <= 0) throw ProblemException.BadRequest(StockErrors.DocumentInvalid, "The quantity must be above 0.");
        var (balances, expired) = allowExpired ? new IssuableStock(await BalancesAsync(storeId, productId, variantId, ct), 0) : await IssuableAsync(storeId, productId, variantId, ct);
        if (batchId is { } chosen)
        {
            var batch = await db.StockBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == chosen && b.ProductId == productId, ct)
                ?? throw ProblemException.BadRequest(StockErrors.BatchNotFound, "Choose a batch of this product.");
            if (expired > 0 && batch.Expiry < BusinessDate.Of(clock.UtcNow))
                throw new ProblemException(409, StockErrors.Insufficient, $"Batch {batch.BatchNo} expired on {batch.Expiry:dd-MMM-yyyy}: it cannot be issued.");
            balances = balances.Where(b => b.BatchId == chosen).ToList();
        }

        var available = balances.Sum(b => b.Qty);
        if (available < baseQty)
            throw new ProblemException(409, StockErrors.Insufficient, await ShortMessageAsync(storeId, productId, available, baseQty, batchId is not null, ct)
                + (expired > 0 && batchId is null ? $" {expired:0.###} more is expired and cannot be issued." : ""));

        var parts = new List<StockPart>();
        var left = baseQty;
        foreach (var b in balances)
        {
            if (left <= 0) break;
            var take = Math.Min(left, b.Qty);
            // The last of a batch takes exactly what is left of its value, so rounding never strands a few paisa.
            var value = take == b.Qty ? b.Value : Math.Min(b.Value, Money(take * b.UnitCost));
            parts.Add(new StockPart(b.BatchId, b.BatchNo, b.ReceivedDate, take, b.UnitCost, value));
            left -= take;
        }
        return parts;
    }

    /// <summary>Stock in: a new batch and its first ledger row.</summary>
    public Task<StockPart> ReceiveAsync(StockReceipt r, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (r.BaseQty <= 0) throw ProblemException.BadRequest(StockErrors.DocumentInvalid, "The quantity must be above 0.");
        if (r.UnitCost < 0) throw ProblemException.BadRequest(StockErrors.DocumentInvalid, "The cost cannot be below 0.");
        await EnsureStockedAsync(r.ProductId, ct);
        var store = await StoreAsync(r.StoreId, ct);
        await LockAsync(r.ProductId, ct);
        var variantId = await db.VariantForLineAsync(r.ProductId, r.VariantId, ct);

        var batchNo = r.BatchNo?.Trim() is { Length: > 0 } typed ? typed
            : $"{r.DocNo ?? r.DocType}/{await db.StockBatches.CountAsync(b => b.SourceId == r.DocId, ct) + 1}";
        if (await db.StockBatches.AnyAsync(b => b.ProductId == r.ProductId && b.BatchNo == batchNo, ct))
            throw new ProblemException(409, StockErrors.BatchNoTaken, $"Batch {batchNo} already exists for this product.");

        var unitCost = Math.Round(r.UnitCost, 4, MidpointRounding.AwayFromZero);
        var value = r.Value is { } v ? Money(v) : Money(r.BaseQty * unitCost);
        var batch = new StockBatch
        {
            Id = Uuid.New(), ProductId = r.ProductId, VariantId = variantId, BatchNo = batchNo, SourceType = r.DocType, SourceId = r.DocId, ReceivedDate = r.Date,
            UnitCost = unitCost, QtyIn = r.BaseQty, Expiry = r.Expiry, MfgDate = r.MfgDate, LastPurchasePrice = r.LastPurchasePrice, Notes = Clean(r.Notes), CreatedAt = clock.UtcNow,
        };
        db.StockBatches.Add(batch);
        db.StockLedger.Add(Row(store, r.ProductId, variantId, batch.Id, r.DocType, r.DocId, r.DocLineId, r.DocNo, r.Date, r.BaseQty, 0, unitCost, value, 0));
        await db.SaveChangesAsync(ct);
        return new StockPart(batch.Id, batch.BatchNo, batch.ReceivedDate, r.BaseQty, unitCost, value);
    }, ct);

    /// <summary>Stock out of a store, FIFO or from the chosen batch. Returns what each batch gave, at its own cost.</summary>
    public Task<IReadOnlyList<StockPart>> IssueAsync(StockIssue i, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await StoreAsync(i.StoreId, ct);
        await EnsureStockedAsync(i.ProductId, ct);
        await LockAsync(i.ProductId, ct);
        var variantId = await db.VariantForLineAsync(i.ProductId, i.VariantId, ct);
        var parts = await PickAsync(i.StoreId, i.ProductId, variantId, i.BaseQty, i.BatchId, ct, i.AllowExpired);
        foreach (var p in parts)
            db.StockLedger.Add(Row(store, i.ProductId, variantId, p.BatchId, i.DocType, i.DocId, i.DocLineId, i.DocNo, i.Date, 0, p.Qty, p.UnitCost, 0, p.Value));
        await db.SaveChangesAsync(ct);
        return parts;
    }, ct);

    /// <summary>
    /// A batch weighed again: its quantity in the store changes by <paramref name="delta"/> base units at no value, so what is left of
    /// it costs its remaining value over the new quantity from now on. Issues already made keep their cost, so the stock account and
    /// the ledger still agree and no voucher is needed. Returns the batch's new cost per base unit.
    /// </summary>
    public Task<decimal> ReweighAsync(Guid storeId, Guid batchId, decimal delta, DateOnly date, string docType, Guid docId, Guid? docLineId, string? docNo,
        CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await StoreAsync(storeId, ct);
        var batch = await db.StockBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct)
            ?? throw ProblemException.BadRequest(StockErrors.BatchNotFound, "Batch not found.");
        await LockAsync(batch.ProductId, ct);
        var sums = await db.StockLedger.AsNoTracking().Where(l => l.BatchId == batchId).GroupBy(l => 1)
            .Select(g => new { Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut), Here = g.Sum(l => l.StoreId == storeId ? l.QtyIn - l.QtyOut : 0) })
            .FirstOrDefaultAsync(ct);
        var (qty, value, here) = (sums?.Qty ?? 0, sums?.Value ?? 0, sums?.Here ?? 0);
        if (delta < 0 && -delta > here)
            throw new ProblemException(409, StockErrors.Insufficient,
                $"Only {here:0.###} of batch {batch.BatchNo} is left in {store.Name}: what already went out cannot be weighed again.");
        var left = qty + delta;
        if (left <= 0 && value != 0)
            throw new ProblemException(409, StockErrors.Insufficient,
                $"Nothing of batch {batch.BatchNo} would be left to carry its value of {value:N2}. Record the shortage with a stock count instead.");
        var unitCost = left > 0 ? Math.Round(value / left, 4, MidpointRounding.AwayFromZero) : batch.UnitCost;
        db.StockLedger.Add(Row(store, batch.ProductId, batch.VariantId, batch.Id, docType, docId, docLineId, docNo, date, Math.Max(delta, 0), Math.Max(-delta, 0), unitCost, 0, 0));
        batch.UnitCost = unitCost;   // what the next issue takes per base unit
        await db.SaveChangesAsync(ct);
        return unitCost;
    }, ct);

    /// <summary>The other half of a transfer: the same batches, at the same cost, arrive in another store. Each batch keeps its variant.</summary>
    public Task MoveInAsync(
        Guid storeId, Guid productId, IReadOnlyList<StockPart> parts, DateOnly date, string docType, Guid docId, Guid? docLineId, string? docNo,
        CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await StoreAsync(storeId, ct);
        var ids = parts.Select(p => p.BatchId).Distinct().ToList();
        var variantOf = await db.StockBatches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.VariantId, ct);
        foreach (var p in parts)
            db.StockLedger.Add(Row(store, productId, variantOf[p.BatchId], p.BatchId, docType, docId, docLineId, docNo, date, p.Qty, 0, p.UnitCost, p.Value, 0));
        await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>
    /// The undo of <see cref="MoveInAsync"/>: the same batch parts leave the store at the cost they came in at, so a reversed voucher
    /// still matches the stock. Refused when a batch no longer holds its part in this store (sold or moved since).
    /// </summary>
    public Task MoveOutAsync(
        Guid storeId, Guid productId, IReadOnlyList<StockPart> parts, DateOnly date, string docType, Guid docId, Guid? docLineId, string? docNo,
        CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await StoreAsync(storeId, ct);
        await LockAsync(productId, ct);
        var ids = parts.Select(p => p.BatchId).Distinct().ToList();
        var batches = await db.StockBatches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var here = await db.StockLedger.AsNoTracking().Where(l => l.StoreId == storeId && ids.Contains(l.BatchId)).GroupBy(l => l.BatchId)
            .Select(g => new { g.Key, Qty = g.Sum(l => l.QtyIn - l.QtyOut) }).ToDictionaryAsync(x => x.Key, x => x.Qty, ct);
        foreach (var g in parts.GroupBy(p => p.BatchId))
            if (here.GetValueOrDefault(g.Key) < g.Sum(p => p.Qty))
                throw new ProblemException(409, StockErrors.Insufficient,
                    $"Batch {batches[g.Key].BatchNo} has only {here.GetValueOrDefault(g.Key):0.###} left in {store.Name}: what came back was sold or moved since.");
        foreach (var p in parts)
            db.StockLedger.Add(Row(store, productId, batches[p.BatchId].VariantId, p.BatchId, docType, docId, docLineId, docNo, date, 0, p.Qty, p.UnitCost, 0, p.Value));
        await db.SaveChangesAsync(ct);
    }, ct);

    private StockLedgerEntry Row(
        Store store, Guid productId, Guid variantId, Guid batchId, string docType, Guid docId, Guid? docLineId, string? docNo, DateOnly date,
        decimal qtyIn, decimal qtyOut, decimal unitCost, decimal valueIn, decimal valueOut) => new()
    {
        Id = Uuid.New(), BranchId = store.BranchId, StoreId = store.Id, ProductId = productId, VariantId = variantId, BatchId = batchId, DocType = docType, DocId = docId,
        DocLineId = docLineId, DocNo = docNo, Date = date, QtyIn = qtyIn, QtyOut = qtyOut, UnitCost = unitCost, ValueIn = valueIn, ValueOut = valueOut,
        CreatedAt = clock.UtcNow,
    };

    private async Task<Store> StoreAsync(Guid storeId, CancellationToken ct) =>
        await db.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == storeId, ct)
        ?? throw ProblemException.NotFound(StockErrors.StoreNotFound, "Store not found.");

    /// <summary>
    /// Locks all products of a document up front, always in the same order, so two documents with the same products
    /// in a different line order never wait on each other. The per-line locks after this are taken again for free.
    /// </summary>
    public async Task LockProductsAsync(IEnumerable<Guid> productIds, CancellationToken ct = default)
    {
        foreach (var id in productIds.Distinct().Order()) await LockAsync(id, ct);
    }

    /// <summary>One writer per product at a time: two issues must not take the same batch.</summary>
    private Task LockAsync(Guid productId, CancellationToken ct) => AccountsLock.AcquireAsync(db, TenantId, $"stock:{productId:N}", ct);

    private async Task<string> ShortMessageAsync(Guid storeId, Guid productId, decimal available, decimal wanted, bool oneBatch, CancellationToken ct)
    {
        var p = await (from x in db.Products.AsNoTracking()
                       join u in db.MeasureUnits on x.BaseUnitId equals u.Id
                       where x.Id == productId
                       select new { x.Name, u.Code }).FirstOrDefaultAsync(ct);
        var store = await db.Stores.Where(s => s.Id == storeId).Select(s => s.Name).FirstOrDefaultAsync(ct);
        return $"{p?.Name}: only {available:0.###} {p?.Code} {(oneBatch ? "left in this batch" : "in stock")} in {store}; {wanted:0.###} needed.";
    }

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
