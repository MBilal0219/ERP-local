using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Fiscal;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Tax;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Company.Series;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Variants;
using EAS.PropertyERP.Modules.Stock.Ledger;
using EAS.PropertyERP.Modules.Stock.Stores;
using EAS.PropertyERP.Modules.Stock;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Purchasing;

/// <summary>
/// Purchases (ERP module 08), DRAFT → POSTED, in three kinds: Direct (goods and the vendor's bill on one screen),
/// GRN (goods only, against a purchase order or not) and Bill (the vendor's bill of posted GRN lines).
/// <list type="bullet">
/// <item>GRN post: stock in at the line rate; voucher GRV: Dr stock / Cr goods received, not billed (GRNI).</item>
/// <item>Bill post: no stock. Voucher PUV: Dr GRNI for the GRN value, Dr input tax, the rest (rate change, charges, discount)
/// to purchase price differences, Cr the vendor for the total. A GRN line is on one live bill at most.</item>
/// <item>Post: one stock batch per line at its landed cost, (amount + share of freight, charges and bill discount) / base qty;
/// stock ledger GRN in. Voucher PUV: Dr stock (by product type) / Cr the vendor's own account for the total.</item>
/// <item>Paid now: a second voucher, CPV or BPV by the account's type: Dr vendor / Cr cash or bank.</item>
/// <item>Cancel: only while none of its stock has moved. Its batches leave the store and both vouchers are reversed.</item>
/// </list>
/// A posted purchase is never edited; a rate change is simply a new batch.
/// </summary>
public sealed class PurchaseService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, StoreService stores, StockLedgerWriter ledger, ProductService products,
    SeriesService series, FiscalService fiscal, IPostingService posting, AccountMappingService mappings, PayablesService payables,
    TaxService tax, IAuditLogger audit, IClock clock)
{
    public const int MaxLines = 300;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ read

    public async Task<IReadOnlyList<PurchaseListItem>> ListAsync(PurchaseStatus? status, Guid? vendorPartyId, DateOnly? from, DateOnly? to,
        PurchaseKind? kind = null, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var query = db.Purchases.AsNoTracking().Where(p => visible.Contains(p.BranchId));
        if (kind is { } k) query = query.Where(p => p.Kind == k);
        if (status is { } s) query = query.Where(p => p.Status == s);
        if (vendorPartyId is { } v) query = query.Where(p => p.VendorPartyId == v);
        if (from is { } f) query = query.Where(p => p.Date >= f);
        if (to is { } t) query = query.Where(p => p.Date <= t);
        var rows = await (from p in query
                          join party in db.Parties on p.VendorPartyId equals party.Id
                          join st in db.Stores on p.StoreId equals st.Id
                          join je in db.JournalEntries on p.JournalEntryId equals je.Id into jej
                          from je in jej.DefaultIfEmpty()
                          orderby p.Date descending, p.CreatedAt descending
                          select new { p, VendorName = party.Name, party.LedgerAccountId, StoreName = st.Name, Lines = p.Lines.Count, VoucherNo = je != null ? je.VoucherNo : null })
            .Take(1000).ToListAsync(ct);

        var accounts = rows.Where(r => r.p.Status == PurchaseStatus.Posted).Select(r => r.LedgerAccountId).Distinct().ToList();
        var outstanding = accounts.Count > 0 ? await payables.OutstandingByPurchaseAsync(accounts, ct) : new Dictionary<Guid, decimal>();
        var grnIds = rows.Where(r => r.p.Kind == PurchaseKind.Grn).Select(r => r.p.Id).ToList();
        var billed = grnIds.Count > 0 ? await BilledLinesAsync(grnIds, ct) : new Dictionary<Guid, int>();
        return rows.Select(r => new PurchaseListItem(r.p.Id, r.p.Status, r.p.PurchaseNo, r.p.Date, r.p.VendorPartyId, r.VendorName, r.p.VendorBillNo,
            r.p.BranchId, r.StoreName, r.Lines, r.p.Total, r.p.PaidAmount,
            r.p.Status == PurchaseStatus.Posted && r.p.Kind != PurchaseKind.Grn ? outstanding.GetValueOrDefault(r.p.Id) : null, r.p.DueDate, r.VoucherNo,
            r.p.Kind, r.p.Kind == PurchaseKind.Grn ? billed.GetValueOrDefault(r.p.Id) : null)).ToList();
    }

    /// <summary>Per GRN: how many of its lines a live (draft or posted) bill has taken.</summary>
    private async Task<Dictionary<Guid, int>> BilledLinesAsync(IReadOnlyCollection<Guid> grnIds, CancellationToken ct) =>
        await (from bl in db.PurchaseLines
               join b in db.Purchases on bl.PurchaseId equals b.Id
               join gl in db.PurchaseLines on bl.GrnLineId equals gl.Id
               where b.Status != PurchaseStatus.Cancelled && grnIds.Contains(gl.PurchaseId)
               group gl.Id by gl.PurchaseId into g
               select new { g.Key, Count = g.Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    /// <summary>Posted GRN lines of the vendor that no live bill has taken, oldest first: what the bill form offers.</summary>
    public async Task<IReadOnlyList<UnbilledGrnLine>> UnbilledGrnLinesAsync(Guid vendorPartyId, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var taken = from bl in db.PurchaseLines
                    join b in db.Purchases on bl.PurchaseId equals b.Id
                    where b.Status != PurchaseStatus.Cancelled && bl.GrnLineId != null
                    select bl.GrnLineId!.Value;
        var grns = await db.Purchases.AsNoTracking()
            .Where(g => g.Kind == PurchaseKind.Grn && g.Status == PurchaseStatus.Posted && g.VendorPartyId == vendorPartyId && visible.Contains(g.BranchId)
                        && g.Lines.Any(l => !taken.Contains(l.Id)))
            .OrderBy(g => g.Date).ThenBy(g => g.Number).Take(200).Select(g => g.Id).ToListAsync(ct);
        var result = new List<UnbilledGrnLine>();
        // shortcut: one detail read per waiting GRN (≤ 200); fine for a vendor's open GRNs, batch the reads if a vendor ever has hundreds.
        foreach (var id in grns)
        {
            var g = await GetAsync(id, ct);
            var takenHere = await taken.Where(t => g.Lines.Select(l => l.Id).Contains(t)).ToListAsync(ct);
            result.AddRange(g.Lines.Where(l => !takenHere.Contains(l.Id)).Select(l => new UnbilledGrnLine(g.Id, g.PurchaseNo!, g.Date, g.StoreId, g.StoreName, l)));
        }
        return result;
    }

    public async Task<PurchaseDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Purchases.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        if (!(await branches.GetAsync(ct)).Allows(p.BranchId)) throw NotFound();

        var vendor = await db.Parties.AsNoTracking().Where(x => x.Id == p.VendorPartyId).Select(x => new { x.Name, x.LedgerAccountId }).FirstAsync(ct);
        var storeName = await db.Stores.Where(s => s.Id == p.StoreId).Select(s => s.Name).FirstAsync(ct);
        var branchName = await db.Branches.Where(b => b.Id == p.BranchId).Select(b => b.Name).FirstAsync(ct);
        var entryIds = new[] { p.JournalEntryId, p.PaymentEntryId }.Where(x => x is not null).Select(x => x!.Value).ToList();
        var voucherNos = await db.JournalEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.VoucherNo, ct);
        var paidFrom = p.PaidFromAccountId is { } pa ? await db.AccountNodes.Where(a => a.Id == pa).Select(a => a.Name).FirstOrDefaultAsync(ct) : null;

        var productIds = p.Lines.Select(l => l.ProductId).Distinct().ToList();
        var productRows = await (from pr in db.Products.AsNoTracking()
                                 join u in db.MeasureUnits on pr.BaseUnitId equals u.Id
                                 where productIds.Contains(pr.Id)
                                 select new { pr.Id, pr.Sku, pr.Name, pr.Type, BaseCode = u.Code }).ToDictionaryAsync(x => x.Id, ct);
        var unitIds = p.Lines.Select(l => l.ProductUnitId).Distinct().ToList();
        var unitCodes = await (from pu in db.ProductUnits.AsNoTracking()
                               join mu in db.MeasureUnits on pu.UnitId equals mu.Id into muj
                               from mu in muj.DefaultIfEmpty()
                               where unitIds.Contains(pu.Id)
                               select new { pu.Id, Code = pu.PackName ?? mu!.Code }).ToDictionaryAsync(u => u.Id, u => u.Code, ct);

        decimal? outstanding = null;
        var canCancel = false;
        IReadOnlyList<PurchaseLink>? bills = null;
        if (p.Kind == PurchaseKind.Grn)
            bills = await (from bl in db.PurchaseLines
                           join b in db.Purchases on bl.PurchaseId equals b.Id
                           join gl in db.PurchaseLines on bl.GrnLineId equals gl.Id
                           where gl.PurchaseId == p.Id
                           select new { b.Id, b.PurchaseNo, b.Status, b.CreatedAt }).Distinct()
                .OrderBy(b => b.CreatedAt).Select(b => new PurchaseLink(b.Id, b.PurchaseNo, b.Status)).ToListAsync(ct);
        if (p.Status == PurchaseStatus.Posted)
        {
            if (p.Kind != PurchaseKind.Grn) outstanding = (await payables.OutstandingByPurchaseAsync([vendor.LedgerAccountId], ct)).GetValueOrDefault(p.Id);
            canCancel = p.Kind == PurchaseKind.Bill
                || (await UntouchedAsync(p, ct) && (bills is null || bills.All(b => b.Status == PurchaseStatus.Cancelled)));
        }

        var orderLineIds = p.Lines.Where(l => l.OrderLineId is not null).Select(l => l.OrderLineId!.Value).ToList();
        var orderNos = orderLineIds.Count == 0 ? [] : await (from ol in db.PurchaseOrderLines
                                                             join o in db.PurchaseOrders on ol.OrderId equals o.Id
                                                             where orderLineIds.Contains(ol.Id)
                                                             select new { ol.Id, o.OrderNo }).ToDictionaryAsync(x => x.Id, x => x.OrderNo, ct);
        var grnLineIds = p.Lines.Where(l => l.GrnLineId is not null).Select(l => l.GrnLineId!.Value).ToList();
        var grnLines = grnLineIds.Count == 0 ? [] : await (from gl in db.PurchaseLines
                                                           join g in db.Purchases on gl.PurchaseId equals g.Id
                                                           where grnLineIds.Contains(gl.Id)
                                                           select new { gl.Id, g.PurchaseNo, gl.Rate }).ToDictionaryAsync(x => x.Id, ct);

        var variants = await db.VariantLabelsAsync(p.Lines.Select(l => l.VariantId), ct);
        var lines = p.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var pr = productRows[l.ProductId];
            var v = variants[l.VariantId];
            return new PurchaseLineItem(l.Id, l.LineNo, l.ProductId, pr.Sku, pr.Name, pr.Type, l.ProductUnitId, unitCodes.GetValueOrDefault(l.ProductUnitId, "?"),
                l.Qty, l.Factor, l.BaseQty, pr.BaseCode, l.Rate, l.DiscountPercent, l.DiscountAmount, l.Amount, l.LandedShare, l.UnitCost, l.BatchNo, l.BatchId,
                l.WeightSlipNo, l.Notes, v.Id, v.Sku, v.Name, l.TaxPercent, l.TaxAmount, l.Expiry, l.MfgDate,
                l.OrderLineId, l.OrderLineId is { } ol ? orderNos.GetValueOrDefault(ol) : null,
                l.GrnLineId, l.GrnLineId is { } gl ? grnLines.GetValueOrDefault(gl)?.PurchaseNo : null, l.GrnLineId is { } g2 ? grnLines.GetValueOrDefault(g2)?.Rate : null);
        }).ToList();

        return new PurchaseDetail(p.Id, p.Status, p.PurchaseNo, p.Date, p.VendorPartyId, vendor.Name, vendor.LedgerAccountId, p.VendorBillNo, p.DueDate,
            p.BiltyNo, p.VehicleNo, p.Notes, p.BranchId, branchName, p.StoreId, storeName, p.Subtotal, p.Discount, p.Freight, p.OtherCharges, p.LandedBasis,
            p.Total, p.PaidAmount, p.PaidFromAccountId, paidFrom, outstanding, p.JournalEntryId,
            p.JournalEntryId is { } je ? voucherNos.GetValueOrDefault(je) : null, p.PaymentEntryId,
            p.PaymentEntryId is { } pe ? voucherNos.GetValueOrDefault(pe) : null, p.PostedAt, p.CancelDate, p.CancelReason, canCancel, p.CreatedAt, lines, p.TaxTotal, p.Kind, bills);
    }

    // ------------------------------------------------------------------ drafts

    /// <summary>The bill's sales tax and total as saving would work them out (the rate of its date, each product's own). Writes nothing.</summary>
    public async Task<PurchasePreview> PreviewAsync(SavePurchaseCommand c, CancellationToken ct = default)
    {
        var draft = new Purchase { Id = Guid.Empty, Kind = c.Kind };
        await FillAsync(draft, c with { PaidAmount = 0, PaidFromAccountId = null }, ct);
        return new PurchasePreview(draft.TaxTotal, draft.Total);
    }

    public Task<Guid> CreateAsync(SavePurchaseCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var p = new Purchase { Id = Uuid.New(), Kind = c.Kind, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await FillAsync(p, c, ct);
        db.Purchases.Add(p);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseSaved, p, ct);
        return p.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SavePurchaseCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var p = await DraftForWriteAsync(id, ct);
        if (p.Kind != c.Kind) throw Invalid("A draft keeps its kind: a GRN stays a GRN, a bill a bill.");
        db.PurchaseLines.RemoveRange(p.Lines);
        await db.SaveChangesAsync(ct);   // old lines out first: the new ones reuse their line numbers
        p.Lines.Clear();
        await FillAsync(p, c, ct);
        db.PurchaseLines.AddRange(p.Lines);   // new rows with their ids set: tell EF they are new, not changed
        p.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseSaved, p, ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var p = await DraftForWriteAsync(id, ct);
        if (p.PurchaseNo is not null)   // unposted once: its number and reversed vouchers stay on record, so it is closed as cancelled
        {
            p.Status = PurchaseStatus.Cancelled;
            (p.CancelDate, p.CancelReason, p.UpdatedAt) = (p.Date, "Deleted after it was unposted", clock.UtcNow);
            await db.SaveChangesAsync(ct);
            await AuditAsync(AuditActions.PurchaseCancelled, p, ct);
            return;
        }
        db.Purchases.Remove(p);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseDeleted, p, ct);
    }, ct);

    // ------------------------------------------------------------------ post

    public Task PostAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var p = await DraftForWriteAsync(id, ct);
        await fiscal.EnsureOpenAsync(p.Date, ct);
        var store = await stores.ForWriteAsync(p.StoreId, ct);
        var vendor = await VendorAsync(p.VendorPartyId, store.BranchId, ct);
        // Products, units and branches are checked again: they may have changed since the draft was saved.
        var inputs = p.Lines.OrderBy(l => l.LineNo).Select(ToInput).ToList();
        var resolved = p.Kind == PurchaseKind.Bill ? await ResolveBillLinesAsync(inputs, p, ct) : await ResolveLinesAsync(inputs, store.BranchId, ct);
        if (p.Kind != PurchaseKind.Bill) await CheckOrderLinesAsync(p.Lines, vendor.Id, store.BranchId, ct);

        if (p.PurchaseNo is null)   // an unposted document keeps its number when posted again
        {
            var number = await series.NextAsync(p.Kind == PurchaseKind.Grn ? DocumentTypes.GoodsReceipt : DocumentTypes.Purchase, store.BranchId, p.Date, ct);
            (p.Number, p.PurchaseNo) = (number.Number, number.Text);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            throw new ProblemException(409, PurchasingErrors.Invalid, $"Number {p.PurchaseNo} is already used. Check the series in Settings → Series setup.");
        }

        if (p.Kind == PurchaseKind.Bill)
        {
            p.JournalEntryId = await PostBillAsync(p, vendor, store.BranchId, ct);
        }
        else
        {
        var values = new List<(ProductType Type, decimal Value)>();
        await ledger.LockProductsAsync(p.Lines.Select(l => l.ProductId), ct);
        foreach (var (line, r) in p.Lines.OrderBy(l => l.LineNo).Zip(resolved))
        {
            var value = line.Amount + line.LandedShare;
            var part = await ledger.ReceiveAsync(new StockReceipt(store.Id, line.ProductId, line.BaseQty, value / line.BaseQty, p.Date, StockDocTypes.Grn,
                p.Id, line.Id, p.PurchaseNo, line.BatchNo ?? $"{p.PurchaseNo}/{line.LineNo}", LastPurchasePrice: line.Rate / line.Factor,
                Expiry: line.Expiry, MfgDate: line.MfgDate, Notes: line.Notes, Value: value, VariantId: line.VariantId), ct);
            (line.UnitCost, line.BatchId, line.BatchNo) = (part.UnitCost, part.BatchId, part.BatchNo);
            values.Add((r.Product.Type, part.Value));
        }

        if (p.Kind == PurchaseKind.Grn && p.Total > 0)   // goods only: owed once the bill comes
        {
            var post = (await ByAccountAsync(values, ct)).Select(g => PostLine.Dr(g.AccountId, g.Value, "Stock received")).ToList();
            var grni = await mappings.ResolveAsync(AccountMappingKeys.GoodsReceivedNotBilled, ct);
            post.Add(PostLine.Cr(grni.Id, post.Sum(x => x.Debit), "Goods received, not billed"));
            var narration = $"Goods received {p.PurchaseNo} from {vendor.Name}" + (p.VendorBillNo is { } dc ? $", challan {dc}" : "");
            p.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.GoodsReceived, store.BranchId, p.Date, narration, post,
                Reference: p.PurchaseNo, SourceType: VoucherSources.Purchase, SourceId: p.Id), ct);
        }
        else if (p.Total > 0)   // free goods: stock only, nothing owed
        {
            var post = new List<PostLine>();
            foreach (var g in await ByAccountAsync(values, ct))
                post.Add(PostLine.Dr(g.AccountId, g.Value, "Stock received"));
            if (p.TaxTotal > 0) post.Add(PostLine.Dr((await mappings.ResolveAsync(AccountMappingKeys.InputTax, ct)).Id, p.TaxTotal, "Sales tax paid"));
            post.Add(PostLine.Cr(vendor.LedgerAccountId, p.Total, p.VendorBillNo is { } bill ? $"Bill {bill}" : "Purchase"));
            var narration = $"Purchase {p.PurchaseNo} from {vendor.Name}" + (p.VendorBillNo is { } b ? $", bill {b}" : "");
            p.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Purchase, store.BranchId, p.Date, narration, post,
                Reference: p.PurchaseNo, SourceType: VoucherSources.Purchase, SourceId: p.Id), ct);
        }
        }

        if (p.PaidAmount > 0)
        {
            var account = await PaidFromAsync(p.PaidFromAccountId, ct);
            var type = account.Type == AccountType.Cash ? VoucherTypes.CashPayment : VoucherTypes.BankPayment;
            p.PaymentEntryId = await posting.PostAsync(new PostVoucherCommand(type, store.BranchId, p.Date, $"Paid for purchase {p.PurchaseNo} to {vendor.Name}",
                [PostLine.Dr(vendor.LedgerAccountId, p.PaidAmount, $"Paid for {p.PurchaseNo}"), PostLine.Cr(account.Id, p.PaidAmount, $"Paid for {p.PurchaseNo}")],
                Reference: p.PurchaseNo, SourceType: VoucherSources.Purchase, SourceId: p.Id), ct);
        }

        p.Status = PurchaseStatus.Posted;
        (p.PostedAt, p.PostedByUserId) = (clock.UtcNow, ActorId);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchasePosted, p, ct);
    }, ct);

    /// <summary>Save the draft and post it in one go ("Save and post").</summary>
    public Task<Guid> CreateAndPostAsync(SavePurchaseCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var id = await CreateAsync(c, ct);
        await PostAsync(id, ct);
        return id;
    }, ct);

    // ------------------------------------------------------------------ cancel

    public Task CancelAsync(Guid id, DateOnly date, string reason, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Invalid("Say why it is cancelled.");
        var p = await PostedForUndoAsync(id, date, ct);
        await UndoPostingAsync(p, date, $"Purchase {p.PurchaseNo} cancelled: {reason.Trim()}", unpost: false, ct);
        p.Status = PurchaseStatus.Cancelled;
        (p.CancelDate, p.CancelReason, p.UpdatedAt) = (date, reason.Trim(), clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseCancelled, p, ct);
    }, ct);

    /// <summary>
    /// Back to a draft to correct it, keeping its number: vouchers are reversed on its own date and its stock taken out again, as a
    /// cancel would. Refused on the same grounds as a cancel (stock used, GRN on a bill).
    /// </summary>
    public Task UnpostAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var p = await db.Purchases.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        p = await PostedForUndoAsync(id, p.Date, ct);
        await UndoPostingAsync(p, p.Date, $"Purchase {p.PurchaseNo} unposted to correct it", unpost: true, ct);
        p.Status = PurchaseStatus.Draft;
        (p.JournalEntryId, p.PaymentEntryId, p.PostedAt, p.PostedByUserId, p.UpdatedAt) = (null, null, null, null, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseUnposted, p, ct);
    }, ct);

    private async Task<Purchase> PostedForUndoAsync(Guid id, DateOnly date, CancellationToken ct)
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"purchase:{id:N}", ct);
        var p = await db.Purchases.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(p.BranchId, ct);
        if (p.Status != PurchaseStatus.Posted) throw Invalid("Only a posted purchase can be cancelled or unposted.");
        if (date < p.Date) throw Invalid("The cancel date cannot be before the purchase date.");
        await fiscal.EnsureOpenAsync(date, ct);
        return p;
    }

    /// <summary>Takes back what posting did. A cancel issues the stock out (history kept); an unpost removes its rows and batches so posting again can make them anew.</summary>
    private async Task UndoPostingAsync(Purchase p, DateOnly date, string narration, bool unpost, CancellationToken ct)
    {

        if (p.Kind == PurchaseKind.Grn)
        {
            await AccountsLock.AcquireAsync(db, TenantId, $"grn-billing:{p.VendorPartyId:N}", ct);
            var lineIds = p.Lines.Select(l => l.Id).ToList();
            var bill = await (from bl in db.PurchaseLines
                              join b in db.Purchases on bl.PurchaseId equals b.Id
                              where bl.GrnLineId != null && lineIds.Contains(bl.GrnLineId.Value) && b.Status != PurchaseStatus.Cancelled
                              select b.PurchaseNo ?? "a draft bill").FirstOrDefaultAsync(ct);
            if (bill is not null)
                throw new ProblemException(409, PurchasingErrors.InUse, $"This GRN is on {bill}. Cancel or delete that bill first.");
        }
        if (p.Kind != PurchaseKind.Bill)   // a bill moved no stock
        {
        await ledger.LockProductsAsync(p.Lines.Select(l => l.ProductId), ct);
        if (!await UntouchedAsync(p, ct))
            throw new ProblemException(409, PurchasingErrors.InUse,
                "Some of this purchase's stock has already been used or moved, so it cannot be cancelled. Enter a purchase return instead.");

        if (unpost)
        {
            var batchIds = p.Lines.Select(l => l.BatchId!.Value).ToList();   // UntouchedAsync: every line has its batch
            await db.StockLedger.Where(l => l.DocId == p.Id && l.DocType == StockDocTypes.Grn).ExecuteDeleteAsync(ct);
            foreach (var line in p.Lines)
            {
                if (line.BatchNo == $"{p.PurchaseNo}/{line.LineNo}") line.BatchNo = null;   // an auto lot no is made again on posting
                (line.BatchId, line.UnitCost) = (null, null);
            }
            await db.SaveChangesAsync(ct);
            await db.StockBatches.Where(b => batchIds.Contains(b.Id)).ExecuteDeleteAsync(ct);
        }
        else
        {
        foreach (var line in p.Lines.OrderBy(l => l.LineNo))
            await ledger.IssueAsync(new StockIssue(p.StoreId, line.ProductId, line.BaseQty, date, StockDocTypes.GrnCancel, p.Id, line.Id, p.PurchaseNo,
                line.BatchId, line.VariantId), ct);
        }
        }
        if (p.PaymentEntryId is { } pay) await posting.ReverseAsync(pay, date, narration, ct);
        if (p.JournalEntryId is { } je) await posting.ReverseAsync(je, date, narration, ct);
    }

    // ------------------------------------------------------------------ helpers

    private sealed record ResolvedLine(PurchaseLineInput Input, ProductDetail Product, ProductUnitItem Unit, decimal BaseQty, ProductVariantItem Variant, decimal Factor,
        Guid? GrnBatchId = null, decimal? GrnUnitCost = null);

    private async Task FillAsync(Purchase p, SavePurchaseCommand c, CancellationToken ct)
    {
        var store = await stores.ForWriteAsync(c.StoreId, ct);
        var vendor = await VendorAsync(c.VendorPartyId, store.BranchId, ct);
        if (c.Discount < 0 || c.Freight < 0 || c.OtherCharges < 0 || c.PaidAmount < 0) throw Invalid("Amounts cannot be below 0.");
        if (c.DueDate is { } due && due < c.Date) throw Invalid("The due date cannot be before the purchase date.");
        if (p.Kind == PurchaseKind.Grn)   // goods only: the money comes with its bill
            c = c with { Discount = 0, Freight = 0, OtherCharges = 0, PaidAmount = 0, PaidFromAccountId = null, DueDate = null };
        p.VendorPartyId = vendor.Id;
        p.BranchId = store.BranchId;
        var lines = p.Kind == PurchaseKind.Bill ? await ResolveBillLinesAsync(c.Lines, p, ct) : await ResolveLinesAsync(c.Lines, store.BranchId, ct);

        (p.BranchId, p.StoreId, p.VendorPartyId, p.Date) = (store.BranchId, store.Id, vendor.Id, c.Date);
        (p.VendorBillNo, p.BiltyNo, p.VehicleNo, p.Notes) = (Clean(c.VendorBillNo), Clean(c.BiltyNo), Clean(c.VehicleNo), Clean(c.Notes));
        p.DueDate = p.Kind == PurchaseKind.Grn ? null : c.DueDate ?? (vendor.CreditDays is > 0 ? c.Date.AddDays(vendor.CreditDays.Value) : null);
        (p.Discount, p.Freight, p.OtherCharges, p.LandedBasis) = (Money(c.Discount), Money(c.Freight), Money(c.OtherCharges), c.LandedBasis);

        var taxRate = await tax.RateOnAsync(c.Date, ct);
        var inventory = await db.InventorySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new Core.Products.InventorySettings();
        var no = 0;
        foreach (var l in lines)
        {
            var (expiry, mfg) = inventory.BatchExpiryEnabled || p.Kind == PurchaseKind.Bill ? (l.Input.Expiry, l.Input.MfgDate) : (null, null);   // off: no expiry field
            if (p.Kind != PurchaseKind.Bill && inventory.BatchExpiryEnabled && inventory.ExpiryRequired && l.Product.IsBatchTracked && expiry is null)
                throw Invalid($"{l.Product.Name}: enter the batch expiry.");
            if (mfg is { } m && expiry is { } e && m > e) throw Invalid($"{l.Product.Name}: the manufacturing date is after the expiry.");
            var gross = Money(l.Input.Qty * l.Input.Rate);
            var percent = l.Input.DiscountAmount is null && p.Kind != PurchaseKind.Grn ? Math.Round(l.Input.DiscountPercent ?? 0, 2) : 0;
            var discount = p.Kind == PurchaseKind.Grn ? 0 : l.Input.DiscountAmount is { } d ? Money(d) : Money(gross * percent / 100);
            if (percent is < 0 or > 100 || discount < 0 || discount > gross) throw Invalid($"{l.Product.Name}: the discount must be between 0 and the line amount.");
            p.Lines.Add(new PurchaseLine
            {
                Id = Uuid.New(), PurchaseId = p.Id, LineNo = ++no, ProductId = l.Product.Id, VariantId = l.Variant.Id,
                ProductUnitId = l.Unit.Id, Qty = l.Input.Qty,
                Factor = l.Factor, BaseQty = l.BaseQty, Rate = l.Input.Rate, DiscountPercent = percent, DiscountAmount = discount,
                Amount = gross - discount, BatchNo = Clean(l.Input.BatchNo), Expiry = expiry, MfgDate = mfg, WeightSlipNo = Clean(l.Input.WeightSlipNo), Notes = Clean(l.Input.Notes),
                TaxPercent = p.Kind == PurchaseKind.Grn ? 0 : TaxService.PercentFor(taxRate, l.Product.TaxPercent),   // tax is on the bill
                OrderLineId = p.Kind == PurchaseKind.Bill ? null : l.Input.OrderLineId, GrnLineId = l.Input.GrnLineId,
                BatchId = l.GrnBatchId, UnitCost = l.GrnUnitCost,
            });
        }
        if (p.Kind != PurchaseKind.Bill && p.Id != Guid.Empty) await CheckOrderLinesAsync(p.Lines, vendor.Id, store.BranchId, ct);
        p.Subtotal = p.Lines.Sum(l => l.Amount);
        if (p.Discount > p.Subtotal) throw Invalid("The bill discount cannot be more than the lines' total.");
        var taxes = TaxService.LineTaxes(p.Lines.Select(l => (l.Amount, l.TaxPercent)).ToList(), p.Discount);
        for (var i = 0; i < p.Lines.Count; i++) p.Lines[i].TaxAmount = taxes[i];
        p.TaxTotal = taxes.Sum();
        p.Total = p.Subtotal - p.Discount + p.Freight + p.OtherCharges + p.TaxTotal;
        Spread(p);

        p.PaidAmount = Money(c.PaidAmount);
        if (p.PaidAmount > p.Total) throw Invalid("Paid now cannot be more than the bill total. Pay an advance from Cash & bank.");
        if (p.PaidAmount > 0)
        {
            var account = await PaidFromAsync(c.PaidFromAccountId, ct);
            p.PaidFromAccountId = account.Id;
        }
        else
        {
            p.PaidFromAccountId = null;
        }
        if (p.Lines.Any(l => l.Amount + l.LandedShare < 0)) throw Invalid("The bill discount makes a line's cost go below 0.");
    }

    /// <summary>Freight + other charges − bill discount, spread by amount or by base quantity; the rounding remainder goes on the last line.</summary>
    internal static void Spread(Purchase p)
    {
        var extra = p.Freight + p.OtherCharges - p.Discount;
        var lines = p.Lines.OrderBy(l => l.LineNo).ToList();
        foreach (var l in lines) l.LandedShare = 0;
        if (extra == 0 || lines.Count == 0) return;
        var weights = lines.Select(l => p.LandedBasis == LandedCostBasis.Quantity ? l.BaseQty : l.Amount).ToList();
        var total = weights.Sum();
        if (total == 0) (weights, total) = (lines.Select(l => l.BaseQty).ToList(), lines.Sum(l => l.BaseQty));
        var given = 0m;
        for (var i = 0; i < lines.Count - 1; i++)
        {
            lines[i].LandedShare = Money(extra * weights[i] / total);
            given += lines[i].LandedShare;
        }
        lines[^1].LandedShare = extra - given;
    }

    private async Task<IReadOnlyList<ResolvedLine>> ResolveLinesAsync(IReadOnlyList<PurchaseLineInput> inputs, Guid branchId, CancellationToken ct)
    {
        if (inputs.Count == 0) throw Invalid("Add at least one product.");
        if (inputs.Count > MaxLines) throw Invalid($"A purchase can have up to {MaxLines} lines.");
        var result = new List<ResolvedLine>();
        var cache = new Dictionary<Guid, ProductDetail>();
        foreach (var i in inputs)
        {
            if (!cache.TryGetValue(i.ProductId, out var p))
                cache[i.ProductId] = p = await products.FindAsync(i.ProductId, visibleOnly: true, ct) ?? throw Invalid("Choose each product from the list.");
            if (!p.IsActive) throw Invalid($"{p.Name} is switched off.");
            if (p.BranchIds.Count > 0 && !p.BranchIds.Contains(branchId)) throw Invalid($"{p.Name} is not used by this branch.");
            var unit = p.Units.FirstOrDefault(u => u.Id == i.ProductUnitId && u.IsActive) ?? throw Invalid($"{p.Name}: choose one of its units.");
            if (i.Qty <= 0) throw Invalid($"{p.Name}: the quantity must be above 0.");
            if (i.Rate < 0) throw Invalid($"{p.Name}: the rate cannot be below 0.");
            var variant = ProductService.VariantOf(p, i.VariantId);
            var factor = ProductService.FactorFor(p, unit, variant);
            var baseQty = Math.Round(i.Qty * factor, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
            if (baseQty == 0) throw Invalid($"{p.Name}: the quantity is too small for its base unit.");
            result.Add(new ResolvedLine(i, p, unit, baseQty, variant, factor));
        }
        return result;
    }

    private static PurchaseLineInput ToInput(PurchaseLine l) =>
        new(l.ProductId, l.ProductUnitId, l.Qty, l.Rate, l.DiscountPercent, l.DiscountAmount, l.BatchNo, l.WeightSlipNo, l.Notes, l.VariantId, l.Expiry, l.MfgDate,
            l.OrderLineId, l.GrnLineId);

    /// <summary>
    /// Bill lines from posted GRN lines of the same vendor and branch, each on no other live bill. Qty, unit, colour / size and lot
    /// come from the GRN line; only the rate and discount are the bill's. Locks the vendor's billing so two bills cannot take one line.
    /// </summary>
    private async Task<IReadOnlyList<ResolvedLine>> ResolveBillLinesAsync(IReadOnlyList<PurchaseLineInput> inputs, Purchase bill, CancellationToken ct)
    {
        if (inputs.Count == 0) throw Invalid("Add at least one GRN line.");
        if (inputs.Count > MaxLines) throw Invalid($"A bill can have up to {MaxLines} lines.");
        if (inputs.Any(i => i.GrnLineId is null)) throw Invalid("Every line of a bill comes from a GRN. For goods without a GRN, enter a direct purchase.");
        var ids = inputs.Select(i => i.GrnLineId!.Value).ToList();
        if (ids.Distinct().Count() != ids.Count) throw Invalid("A GRN line is on the bill twice.");
        if (db.Database.CurrentTransaction is not null) await AccountsLock.AcquireAsync(db, TenantId, $"grn-billing:{bill.VendorPartyId:N}", ct);

        var rows = await (from gl in db.PurchaseLines.AsNoTracking()
                          join g in db.Purchases on gl.PurchaseId equals g.Id
                          where ids.Contains(gl.Id)
                          select new { Line = gl, g.Kind, g.Status, g.VendorPartyId, g.BranchId, g.PurchaseNo }).ToDictionaryAsync(x => x.Line.Id, ct);
        var taken = await (from bl in db.PurchaseLines
                           join b in db.Purchases on bl.PurchaseId equals b.Id
                           where bl.GrnLineId != null && ids.Contains(bl.GrnLineId.Value) && b.Id != bill.Id && b.Status != PurchaseStatus.Cancelled
                           select new { GrnLineId = bl.GrnLineId!.Value, b.PurchaseNo }).ToListAsync(ct);

        var result = new List<ResolvedLine>();
        var cache = new Dictionary<Guid, ProductDetail>();
        foreach (var i in inputs)
        {
            if (!rows.TryGetValue(i.GrnLineId!.Value, out var g) || g.Kind != PurchaseKind.Grn || g.Status != PurchaseStatus.Posted)
                throw Invalid("Choose lines of posted GRNs.");
            if (g.VendorPartyId != bill.VendorPartyId) throw Invalid($"{g.PurchaseNo} is from another vendor.");
            if (g.BranchId != bill.BranchId) throw Invalid($"{g.PurchaseNo} is of another branch.");
            if (taken.FirstOrDefault(t => t.GrnLineId == g.Line.Id) is { } t)
                throw Invalid($"A line of {g.PurchaseNo} is already on {t.PurchaseNo ?? "a draft bill"}.");
            if (i.Rate < 0) throw Invalid("The rate cannot be below 0.");
            var l = g.Line;
            if (!cache.TryGetValue(l.ProductId, out var p))
                cache[l.ProductId] = p = await products.FindAsync(l.ProductId, visibleOnly: false, ct) ?? throw Invalid("A product of the GRN is gone.");
            var unit = p.Units.First(u => u.Id == l.ProductUnitId);
            var variant = p.Variants.First(v => v.Id == l.VariantId);
            var input = i with
            {
                ProductId = l.ProductId, ProductUnitId = l.ProductUnitId, VariantId = l.VariantId, Qty = l.Qty, BatchNo = l.BatchNo,
                Expiry = l.Expiry, MfgDate = l.MfgDate, WeightSlipNo = l.WeightSlipNo, OrderLineId = null,
            };
            result.Add(new ResolvedLine(input, p, unit, l.BaseQty, variant, l.Factor, l.BatchId, l.UnitCost));
        }
        return result;
    }

    /// <summary>Lines received against a purchase order: an open order of this vendor and branch, the same product and colour / size.</summary>
    private async Task CheckOrderLinesAsync(IEnumerable<PurchaseLine> lines, Guid vendorPartyId, Guid branchId, CancellationToken ct)
    {
        var linked = lines.Where(l => l.OrderLineId is not null).ToList();
        if (linked.Count == 0) return;
        var ids = linked.Select(l => l.OrderLineId!.Value).Distinct().ToList();
        var rows = await (from ol in db.PurchaseOrderLines.AsNoTracking()
                          join o in db.PurchaseOrders on ol.OrderId equals o.Id
                          where ids.Contains(ol.Id)
                          select new { ol.Id, ol.ProductId, ol.VariantId, o.OrderNo, o.Status, o.VendorPartyId, o.BranchId }).ToDictionaryAsync(x => x.Id, ct);
        foreach (var l in linked)
        {
            if (!rows.TryGetValue(l.OrderLineId!.Value, out var o)) throw Invalid("Choose lines of a purchase order.");
            if (o.Status != PurchaseOrderStatus.Open) throw Invalid($"{o.OrderNo} is closed. Open it again to receive on it.");
            if (o.VendorPartyId != vendorPartyId) throw Invalid($"{o.OrderNo} is for another vendor.");
            if (o.BranchId != branchId) throw Invalid($"{o.OrderNo} is for another branch.");
            if (o.ProductId != l.ProductId || o.VariantId != l.VariantId) throw Invalid($"Line {l.LineNo}: not the product or colour / size ordered on {o.OrderNo}.");
        }
    }

    /// <summary>
    /// The bill's voucher: Dr goods received, not billed for what its GRN lines put into stock, Dr input tax, the rest of the
    /// bill (rate changes, charges less discount) to purchase price differences; Cr the vendor for the total.
    /// </summary>
    private async Task<Guid?> PostBillAsync(Purchase p, Party vendor, Guid branchId, CancellationToken ct)
    {
        var grnIds = p.Lines.Select(l => l.GrnLineId!.Value).ToList();
        var received = await db.PurchaseLines.Where(l => grnIds.Contains(l.Id)).SumAsync(l => l.Amount + l.LandedShare, ct);
        var difference = p.Total - p.TaxTotal - received;
        if (p.Total == 0 && received == 0) return null;
        var post = new List<PostLine>();
        if (received > 0) post.Add(PostLine.Dr((await mappings.ResolveAsync(AccountMappingKeys.GoodsReceivedNotBilled, ct)).Id, received, "Goods received, billed"));
        if (p.TaxTotal > 0) post.Add(PostLine.Dr((await mappings.ResolveAsync(AccountMappingKeys.InputTax, ct)).Id, p.TaxTotal, "Sales tax paid"));
        if (difference != 0)
        {
            var account = (await mappings.ResolveAsync(AccountMappingKeys.PurchasePriceDifference, ct)).Id;
            post.Add(difference > 0 ? PostLine.Dr(account, difference, "Bill above the GRN value") : PostLine.Cr(account, -difference, "Bill below the GRN value"));
        }
        if (p.Total > 0) post.Add(PostLine.Cr(vendor.LedgerAccountId, p.Total, p.VendorBillNo is { } bill ? $"Bill {bill}" : "Purchase bill"));
        var narration = $"Purchase bill {p.PurchaseNo} from {vendor.Name}" + (p.VendorBillNo is { } b ? $", bill {b}" : "");
        return await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Purchase, branchId, p.Date, narration, post,
            Reference: p.PurchaseNo, SourceType: VoucherSources.Purchase, SourceId: p.Id), ct);
    }

    private async Task<Party> VendorAsync(Guid partyId, Guid branchId, CancellationToken ct)
    {
        var vendor = await db.Parties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == partyId, ct) ?? throw Invalid("Choose the vendor from the list.");
        if ((vendor.Roles & PartyRoles.Vendor) == 0) throw Invalid($"{vendor.Name} is not a vendor. Tick Vendor on the party first.");
        if (!vendor.IsActive) throw Invalid($"{vendor.Name} is switched off.");
        if (vendor.BranchId is { } b && b != branchId) throw Invalid($"{vendor.Name} belongs to another branch.");
        return vendor;
    }

    private async Task<AccountNode> PaidFromAsync(Guid? accountId, CancellationToken ct)
    {
        if (accountId is not { } id) throw Invalid("Choose the cash or bank account it was paid from.");
        var account = await db.AccountNodes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null || account.Type is not (AccountType.Cash or AccountType.Bank) || !account.IsPostable)
            throw Invalid("Paid from must be a cash or bank account.");
        if (!account.IsActive || account.IsFrozen) throw Invalid($"{account.Name} is switched off or frozen.");
        return account;
    }

    private async Task<Purchase> DraftForWriteAsync(Guid id, CancellationToken ct)
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"purchase:{id:N}", ct);   // two clicks must not post it twice
        var p = await db.Purchases.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(p.BranchId, ct);
        if (p.Status != PurchaseStatus.Draft) throw Invalid("A posted purchase cannot be changed. Cancel it and enter it again.");
        return p;
    }

    /// <summary>Every batch of the purchase still holds all it received, in its store, and nothing else went out of it.</summary>
    private async Task<bool> UntouchedAsync(Purchase p, CancellationToken ct)
    {
        var batchIds = p.Lines.Where(l => l.BatchId is not null).Select(l => l.BatchId!.Value).ToList();
        if (batchIds.Count != p.Lines.Count) return false;
        var moved = await db.StockLedger.AsNoTracking()
            .AnyAsync(l => batchIds.Contains(l.BatchId) && !(l.DocId == p.Id && l.DocType == StockDocTypes.Grn), ct);
        return !moved;
    }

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

    private Task AuditAsync(string action, Purchase p, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, ActorId, "Purchase", p.Id,
            new { p.Status, p.PurchaseNo, p.Date, p.VendorPartyId, p.VendorBillNo, p.Total, p.PaidAmount, lines = p.Lines.Count, p.CancelReason }), ct);

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PurchasingErrors.Invalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(PurchasingErrors.NotFound, "Purchase not found.");
}
