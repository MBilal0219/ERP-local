using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Fiscal;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Company.Series;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Variants;
using EAS.PropertyERP.Modules.Stock.Ledger;
using EAS.PropertyERP.Modules.Stock.Stores;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Stock.Documents;

/// <summary>
/// Opening stock, stock transfers and stock counts (ERP module 07 step 5). Each is posted when saved: the stock ledger and
/// its voucher are written in one transaction, and the document is never edited afterwards.
/// <list type="bullet">
/// <item>Opening: new batches at the typed cost. Dr stock account (by product type) / Cr Opening balances.</item>
/// <item>Transfer: the same batches leave one store and arrive in another at the same cost. Between branches:
/// Dr stock (receiving branch) / Cr stock (sending branch); within a branch no voucher.</item>
/// <item>Count: counted − book. A gain is a new batch (Dr stock / Cr Stock gain/loss), a loss leaves FIFO (Dr Stock gain/loss / Cr stock).</item>
/// </list>
/// </summary>
public sealed class StockDocumentService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, StoreService stores, StockLedgerWriter ledger, ProductService products,
    SeriesService series, FiscalService fiscal, IPostingService posting, AccountMappingService mappings, IAuditLogger audit, IClock clock)
{
    public const int MaxLines = 500;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ read

    public async Task<IReadOnlyList<StockDocumentListItem>> ListAsync(StockDocumentKind? kind, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var query = db.StockDocuments.AsNoTracking().Where(d => visible.Contains(d.BranchId) || (d.ToBranchId != null && visible.Contains(d.ToBranchId.Value)));
        if (kind is { } k) query = query.Where(d => d.Kind == k);
        var rows = await (
                from d in query
                join s in db.Stores on d.StoreId equals s.Id
                join ts in db.Stores on d.ToStoreId equals ts.Id into tsj
                from ts in tsj.DefaultIfEmpty()
                join tb in db.Branches on d.ToBranchId equals tb.Id into tbj
                from tb in tbj.DefaultIfEmpty()
                join je in db.JournalEntries on d.JournalEntryId equals je.Id into jej
                from je in jej.DefaultIfEmpty()
                orderby d.Date descending, d.CreatedAt descending
                select new StockDocumentListItem(d.Id, d.Kind, d.DocNo, d.Date, d.BranchId, s.Name, ts != null ? ts.Name : null,
                    tb != null && d.ToBranchId != d.BranchId ? tb.Name : null, d.Lines.Count, d.Value, je != null ? je.VoucherNo : null, d.Notes))
            .Take(1000).ToListAsync(ct);
        return rows;
    }

    public async Task<StockDocumentDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var d = await db.StockDocuments.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        var access = await branches.GetAsync(ct);
        if (!access.Allows(d.BranchId) && !(d.ToBranchId is { } tb && access.Allows(tb))) throw NotFound();

        var storeIds = new[] { d.StoreId, d.ToStoreId ?? d.StoreId };
        var storeNames = await db.Stores.AsNoTracking().Where(s => storeIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var branchIds = new[] { d.BranchId, d.ToBranchId ?? d.BranchId };
        var branchNames = await db.Branches.AsNoTracking().Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var voucherNo = d.JournalEntryId is { } je ? await db.JournalEntries.Where(e => e.Id == je).Select(e => e.VoucherNo).FirstOrDefaultAsync(ct) : null;

        var productIds = d.Lines.Select(l => l.ProductId).Distinct().ToList();
        var productRows = await (from p in db.Products.AsNoTracking()
                                 join u in db.MeasureUnits on p.BaseUnitId equals u.Id
                                 where productIds.Contains(p.Id)
                                 select new { p.Id, p.Sku, p.Name, p.Type, BaseCode = u.Code }).ToDictionaryAsync(p => p.Id, ct);
        var unitIds = d.Lines.Select(l => l.ProductUnitId).Distinct().ToList();
        var unitCodes = await (from pu in db.ProductUnits.AsNoTracking()
                               join mu in db.MeasureUnits on pu.UnitId equals mu.Id into muj
                               from mu in muj.DefaultIfEmpty()
                               where unitIds.Contains(pu.Id)
                               select new { pu.Id, Code = pu.PackName ?? mu!.Code }).ToDictionaryAsync(u => u.Id, u => u.Code, ct);
        var parts = (await (from l in db.StockLedger.AsNoTracking()
                            join b in db.StockBatches on l.BatchId equals b.Id
                            join s in db.Stores on l.StoreId equals s.Id
                            where l.DocId == d.Id
                            orderby l.Seq
                            select new { l.DocLineId, l.QtyIn, l.QtyOut, l.UnitCost, l.ValueIn, l.ValueOut, l.BatchId, b.BatchNo, StoreName = s.Name }).ToListAsync(ct))
            .ToLookup(x => x.DocLineId);

        var variants = await db.VariantLabelsAsync(d.Lines.Select(l => l.VariantId), ct);
        var lines = d.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var p = productRows[l.ProductId];
            var v = variants[l.VariantId];
            return new StockDocumentLineItem(l.Id, l.LineNo, l.ProductId, p.Sku, p.Name, p.Type, l.ProductUnitId, unitCodes.GetValueOrDefault(l.ProductUnitId, "?"),
                l.Qty, l.Factor, l.BaseQty, p.BaseCode, l.BookQty, l.BookQty is { } book ? l.BaseQty - book : null, l.UnitCost, l.BatchNo, l.Value, l.Notes,
                parts[l.Id].Select(x => new StockLinePart(x.QtyIn > 0 ? "In" : "Out", x.BatchId, x.BatchNo, x.StoreName, x.QtyIn > 0 ? x.QtyIn : x.QtyOut,
                    x.UnitCost, x.QtyIn > 0 ? x.ValueIn : x.ValueOut)).ToList(), v.Id, v.Sku, v.Name);
        }).ToList();

        return new StockDocumentDetail(d.Id, d.Kind, d.DocNo, d.Date, d.BranchId, branchNames.GetValueOrDefault(d.BranchId, "?"), d.StoreId,
            storeNames.GetValueOrDefault(d.StoreId, "?"), d.ToStoreId, d.ToStoreId is { } ts ? storeNames.GetValueOrDefault(ts) : null,
            d.ToBranchId is { } tbid && tbid != d.BranchId ? branchNames.GetValueOrDefault(tbid) : null, d.Value, d.JournalEntryId, voucherNo, d.Notes,
            d.CreatedAt, lines);
    }

    // ------------------------------------------------------------------ opening

    public Task<Guid> PostOpeningAsync(PostOpeningCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await stores.ForWriteAsync(c.StoreId, ct);
        await fiscal.EnsureOpenAsync(c.Date, ct);
        var lines = await ResolveLinesAsync(c.Lines, store.BranchId, allowZero: false, ct);
        var expiryRequired = await db.InventorySettings.AnyAsync(s => s.BatchExpiryEnabled && s.ExpiryRequired, ct);
        foreach (var l in lines)
        {
            if (l.Input.Rate is not { } rate || rate < 0) throw Invalid($"{l.Product.Name}: enter the cost.");
            if (expiryRequired && l.Product.IsBatchTracked && l.Input.Expiry is null) throw Invalid($"{l.Product.Name}: enter the batch expiry.");
            if (l.Input.MfgDate is { } mfg && l.Input.Expiry is { } exp && mfg > exp) throw Invalid($"{l.Product.Name}: the manufacturing date is after the expiry.");
            if (l.Input.BatchId is not null) throw Invalid("Opening stock makes new batches; leave the batch empty.");
        }
        var doc = await NewDocumentAsync(StockDocumentKind.Opening, DocumentTypes.StockOpening, store, null, c.Date, c.Notes, lines, ct);

        var values = new List<(ProductType Type, decimal Value)>();
        await ledger.LockProductsAsync(lines.Select(l => l.Product.Id), ct);
        foreach (var (l, row) in lines.Zip(doc.Lines))
        {
            var value = Money(l.Input.Qty * l.Input.Rate!.Value);
            var part = await ledger.ReceiveAsync(new StockReceipt(store.Id, l.Product.Id, row.BaseQty, l.Input.Rate.Value / row.Factor, c.Date,
                StockDocTypes.Opening, doc.Id, row.Id, doc.DocNo, l.Input.BatchNo, Expiry: l.Input.Expiry, MfgDate: l.Input.MfgDate, Notes: l.Input.Notes, Value: value,
                VariantId: row.VariantId), ct);
            (row.UnitCost, row.Value, row.BatchId, row.BatchNo) = (part.UnitCost, part.Value, part.BatchId, part.BatchNo);
            values.Add((l.Product.Type, part.Value));
        }
        doc.Value = values.Sum(v => v.Value);

        var equity = await mappings.ResolveAsync(AccountMappingKeys.OpeningBalanceEquity, ct);
        var post = new List<PostLine>();
        foreach (var g in await ByAccountAsync(values, ct))
            post.Add(PostLine.Dr(g.AccountId, g.Value, "Opening stock"));
        if (doc.Value > 0) post.Add(PostLine.Cr(equity.Id, doc.Value, "Opening stock"));
        return await FinishAsync(doc, store.BranchId, $"Opening stock {doc.DocNo}", post, ct);
    }, ct);

    // ------------------------------------------------------------------ transfer

    public Task<Guid> PostTransferAsync(PostTransferCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (c.FromStoreId == c.ToStoreId) throw Invalid("Choose two different stores.");
        var from = await stores.ForWriteAsync(c.FromStoreId, ct);
        var to = await stores.ForWriteAsync(c.ToStoreId, ct, worked: false);   // sending there needs no rights in it
        await fiscal.EnsureOpenAsync(c.Date, ct);
        var lines = await ResolveLinesAsync(c.Lines, from.BranchId, allowZero: false, ct);
        if (to.BranchId != from.BranchId)
            foreach (var l in lines.Where(l => l.Product.BranchIds.Count > 0 && !l.Product.BranchIds.Contains(to.BranchId)))
                throw Invalid($"{l.Product.Name} is not used by the receiving branch.");
        var doc = await NewDocumentAsync(StockDocumentKind.Transfer, DocumentTypes.StockTransfer, from, to, c.Date, c.Notes, lines, ct);

        var values = new List<(ProductType Type, decimal Value)>();
        await ledger.LockProductsAsync(lines.Select(l => l.Product.Id), ct);
        foreach (var (l, row) in lines.Zip(doc.Lines))
        {
            var parts = await ledger.IssueAsync(new StockIssue(from.Id, l.Product.Id, row.BaseQty, c.Date, StockDocTypes.TransferOut, doc.Id, row.Id, doc.DocNo,
                l.Input.BatchId, row.VariantId), ct);
            await ledger.MoveInAsync(to.Id, l.Product.Id, parts, c.Date, StockDocTypes.TransferIn, doc.Id, row.Id, doc.DocNo, ct);
            row.Value = parts.Sum(p => p.Value);
            if (parts.Count == 1) (row.BatchId, row.BatchNo) = (parts[0].BatchId, parts[0].BatchNo);
            values.Add((l.Product.Type, row.Value));
        }
        doc.Value = values.Sum(v => v.Value);

        var post = new List<PostLine>();
        if (to.BranchId != from.BranchId)
            foreach (var g in await ByAccountAsync(values, ct))
            {
                post.Add(PostLine.Dr(g.AccountId, g.Value, "Stock received") with { BranchId = to.BranchId });
                post.Add(PostLine.Cr(g.AccountId, g.Value, "Stock sent"));
            }
        return await FinishAsync(doc, from.BranchId, $"Stock transfer {doc.DocNo}", post, ct);
    }, ct);

    // ------------------------------------------------------------------ count

    public Task<Guid> PostCountAsync(PostCountCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var store = await stores.ForWriteAsync(c.StoreId, ct);
        await fiscal.EnsureOpenAsync(c.Date, ct);
        var lines = await ResolveLinesAsync(c.Lines, store.BranchId, allowZero: true, ct);
        if (lines.Select(l => l.Variant.Id).Distinct().Count() != lines.Count) throw Invalid("Count each product (and each colour or size) once.");
        var doc = await NewDocumentAsync(StockDocumentKind.Adjustment, DocumentTypes.StockCount, store, null, c.Date, c.Notes, lines, ct);

        var gains = new List<(ProductType Type, decimal Value)>();
        var losses = new List<(ProductType Type, decimal Value)>();
        await ledger.LockProductsAsync(lines.Select(l => l.Product.Id), ct);
        foreach (var (l, row) in lines.Zip(doc.Lines))
        {
            var book = (await ledger.BalancesAsync(store.Id, l.Product.Id, row.VariantId, ct)).Sum(b => b.Qty);
            row.BookQty = book;
            var diff = row.BaseQty - book;
            if (diff > 0)
            {
                var unitCost = l.Input.Rate is { } rate ? rate / row.Factor : await LatestCostAsync(l.Product, ct);
                var part = await ledger.ReceiveAsync(new StockReceipt(store.Id, l.Product.Id, diff, unitCost, c.Date, StockDocTypes.Adjustment, doc.Id, row.Id,
                    doc.DocNo, l.Input.BatchNo, Notes: l.Input.Notes, VariantId: row.VariantId), ct);
                (row.UnitCost, row.Value, row.BatchId, row.BatchNo) = (part.UnitCost, part.Value, part.BatchId, part.BatchNo);
                gains.Add((l.Product.Type, part.Value));
            }
            else if (diff < 0)
            {
                var parts = await ledger.IssueAsync(new StockIssue(store.Id, l.Product.Id, -diff, c.Date, StockDocTypes.Adjustment, doc.Id, row.Id, doc.DocNo,
                    l.Input.BatchId, row.VariantId), ct);
                row.Value = -parts.Sum(p => p.Value);
                if (parts.Count == 1) (row.BatchId, row.BatchNo) = (parts[0].BatchId, parts[0].BatchNo);
                losses.Add((l.Product.Type, -row.Value));
            }
        }
        doc.Value = gains.Sum(g => g.Value) - losses.Sum(l => l.Value);

        var adjustment = await mappings.ResolveAsync(AccountMappingKeys.StockAdjustment, ct);
        var post = new List<PostLine>();
        foreach (var g in await ByAccountAsync(gains, ct))
            post.AddRange([PostLine.Dr(g.AccountId, g.Value, "Stock count gain"), PostLine.Cr(adjustment.Id, g.Value, "Stock count gain")]);
        foreach (var g in await ByAccountAsync(losses, ct))
            post.AddRange([PostLine.Dr(adjustment.Id, g.Value, "Stock count loss"), PostLine.Cr(g.AccountId, g.Value, "Stock count loss")]);
        return await FinishAsync(doc, store.BranchId, $"Stock count {doc.DocNo}", post, ct);
    }, ct);

    // ------------------------------------------------------------------ helpers

    private sealed record ResolvedLine(StockLineInput Input, ProductDetail Product, ProductUnitItem Unit, decimal BaseQty, ProductVariantItem Variant, decimal Factor);

    private async Task<IReadOnlyList<ResolvedLine>> ResolveLinesAsync(IReadOnlyList<StockLineInput> inputs, Guid branchId, bool allowZero, CancellationToken ct)
    {
        if (inputs.Count == 0) throw Invalid("Add at least one product.");
        if (inputs.Count > MaxLines) throw Invalid($"A document can have up to {MaxLines} lines.");
        var result = new List<ResolvedLine>();
        var cache = new Dictionary<Guid, ProductDetail>();
        foreach (var i in inputs)
        {
            if (!cache.TryGetValue(i.ProductId, out var p))
                cache[i.ProductId] = p = await products.FindAsync(i.ProductId, visibleOnly: true, ct) ?? throw Invalid("Choose each product from the list.");
            if (!p.IsActive) throw Invalid($"{p.Name} is switched off.");
            if (p.BranchIds.Count > 0 && !p.BranchIds.Contains(branchId)) throw Invalid($"{p.Name} is not used by this branch.");
            var unit = p.Units.FirstOrDefault(u => u.Id == i.ProductUnitId && u.IsActive) ?? throw Invalid($"{p.Name}: choose one of its units.");
            if (i.Qty < 0 || (!allowZero && i.Qty == 0)) throw Invalid($"{p.Name}: the quantity must be above 0.");
            if (i.Rate is < 0) throw Invalid($"{p.Name}: the cost cannot be below 0.");
            var variant = ProductService.VariantOf(p, i.VariantId);
            var factor = ProductService.FactorFor(p, unit, variant);
            var baseQty = Math.Round(i.Qty * factor, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
            if (baseQty == 0 && !allowZero) throw Invalid($"{p.Name}: the quantity is too small for its base unit.");
            result.Add(new ResolvedLine(i, p, unit, baseQty, variant, factor));
        }
        return result;
    }

    private async Task<StockDocument> NewDocumentAsync(
        StockDocumentKind kind, string documentType, Store store, Store? to, DateOnly date, string? notes, IReadOnlyList<ResolvedLine> lines, CancellationToken ct)
    {
        var number = await series.NextAsync(documentType, store.BranchId, date, ct);
        var doc = new StockDocument
        {
            Id = Uuid.New(), Kind = kind, BranchId = store.BranchId, StoreId = store.Id, ToStoreId = to?.Id, ToBranchId = to?.BranchId,
            Number = number.Number, DocNo = number.Text, Date = date, Notes = Clean(notes), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        var no = 0;
        foreach (var l in lines)
            doc.Lines.Add(new StockDocumentLine
            {
                Id = Uuid.New(), LineNo = ++no, ProductId = l.Product.Id, VariantId = l.Variant.Id, ProductUnitId = l.Unit.Id, Qty = l.Input.Qty, Factor = l.Factor,
                BaseQty = l.BaseQty, Notes = Clean(l.Input.Notes),
            });
        db.StockDocuments.Add(doc);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            throw new ProblemException(409, StockErrors.DocumentInvalid, $"Number {doc.DocNo} is already used. Check the series in Settings → Series setup.");
        }
        return doc;
    }

    private async Task<Guid> FinishAsync(StockDocument doc, Guid branchId, string narration, List<PostLine> lines, CancellationToken ct)
    {
        if (lines.Count >= 2)
            doc.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Stock, branchId, doc.Date, narration, lines,
                Reference: doc.DocNo, SourceType: VoucherSources.StockDocument, SourceId: doc.Id), ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.StockDocumentPosted, TenantId, ActorId, "StockDocument", doc.Id,
            new { doc.Kind, doc.DocNo, doc.Date, doc.StoreId, doc.ToStoreId, doc.Value, lines = doc.Lines.Count }), ct);
        return doc.Id;
    }

    /// <summary>Values summed per stock account; zero amounts dropped.</summary>
    private async Task<IReadOnlyList<(Guid AccountId, decimal Value)>> ByAccountAsync(IEnumerable<(ProductType Type, decimal Value)> values, CancellationToken ct)
    {
        var result = new Dictionary<Guid, decimal>();
        foreach (var g in values.GroupBy(v => StockAccounts.KeyFor(v.Type)))
        {
            var sum = g.Sum(v => v.Value);
            if (sum <= 0) continue;
            var account = await mappings.ResolveAsync(g.Key, ct);
            result[account.Id] = result.GetValueOrDefault(account.Id) + sum;
        }
        return result.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    /// <summary>A count gain without a typed cost: the product's latest batch cost, else its cost rate, else 0.</summary>
    private async Task<decimal> LatestCostAsync(ProductDetail product, CancellationToken ct) =>
        await db.StockBatches.AsNoTracking().Where(b => b.ProductId == product.Id).OrderByDescending(b => b.ReceivedDate).ThenByDescending(b => b.CreatedAt)
            .Select(b => (decimal?)b.UnitCost).FirstOrDefaultAsync(ct) ?? product.CostRate ?? 0m;

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(StockErrors.DocumentInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(StockErrors.DocumentNotFound, "Stock document not found.");
}
