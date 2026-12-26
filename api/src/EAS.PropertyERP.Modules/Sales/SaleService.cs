using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Sales;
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

namespace EAS.PropertyERP.Modules.Sales;

/// <summary>
/// Sales invoices (ERP module 10): goods out of one store and the customer's bill in one document, DRAFT → POSTED.
/// <list type="bullet">
/// <item>Post: each line takes its stock FIFO (oldest batch first) or from the batch it names; the batches' cost is the line's
/// cost. Voucher SIV: Dr the customer's own account (walk-in: the cash or bank account) for the total, Dr discount allowed for
/// line and bill discounts / Cr sales for qty × rate, Cr freight on sales for the freight charged; and Dr cost of goods sold /
/// Cr stock (by product type) for the batch cost. Scrap sells into scrap sales and scrap cost.</item>
/// <item>Received now (credit customer): a second voucher, CRV or BRV by the account's type: Dr cash or bank / Cr customer.</item>
/// <item>Cancel: the same batches come back into the store at their own cost and both vouchers are reversed.</item>
/// </list>
/// Rules (SalesSettings): past the credit limit and below cost warn or stop. Stock never goes below zero.
/// A posted invoice is never edited.
/// </summary>
public sealed class SaleService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, StoreService stores, StockLedgerWriter ledger, ProductService products,
    SeriesService series, FiscalService fiscal, IPostingService posting, AccountMappingService mappings, ReceivablesService receivables,
    SalesSettingsService settings, TaxService tax, IAuditLogger audit, IClock clock, PricePolicy.PricePolicyService policies)
{
    public const int MaxLines = 300;
    public const string WalkInLabel = "Walk-in customer";

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ read

    public async Task<IReadOnlyList<SaleListItem>> ListAsync(SaleStatus? status, Guid? customerPartyId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var query = db.SaleInvoices.AsNoTracking().Where(s => visible.Contains(s.BranchId));
        if (status is { } st) query = query.Where(s => s.Status == st);
        if (customerPartyId is { } c) query = query.Where(s => s.CustomerPartyId == c);
        if (from is { } f) query = query.Where(s => s.Date >= f);
        if (to is { } t) query = query.Where(s => s.Date <= t);
        var rows = await (from s in query
                          join party in db.Parties on s.CustomerPartyId equals party.Id into pj
                          from party in pj.DefaultIfEmpty()
                          join store in db.Stores on s.StoreId equals store.Id
                          join je in db.JournalEntries on s.JournalEntryId equals je.Id into jej
                          from je in jej.DefaultIfEmpty()
                          orderby s.Date descending, s.CreatedAt descending
                          select new
                          {
                              s, CustomerName = party != null ? party.Name : null, AccountId = party != null ? (Guid?)party.LedgerAccountId : null,
                              StoreName = store.Name, Lines = s.Lines.Count, VoucherNo = je != null ? je.VoucherNo : null,
                          })
            .Take(1000).ToListAsync(ct);

        var accounts = rows.Where(r => r.s.Status == SaleStatus.Posted && r.AccountId is not null).Select(r => r.AccountId!.Value).Distinct().ToList();
        var outstanding = accounts.Count > 0 ? await receivables.OutstandingBySaleAsync(accounts, ct) : new Dictionary<Guid, decimal>();
        return rows.Select(r => new SaleListItem(r.s.Id, r.s.Status, r.s.InvoiceNo, r.s.Date, r.s.CustomerPartyId,
            r.CustomerName ?? r.s.WalkInName ?? WalkInLabel, r.s.BranchId, r.StoreName, r.Lines, r.s.Total, r.s.ReceivedAmount,
            r.s.Status == SaleStatus.Posted ? (r.AccountId is null ? 0 : outstanding.GetValueOrDefault(r.s.Id)) : null,
            Profit(r.s), r.s.DueDate, r.VoucherNo)).ToList();
    }

    public async Task<SaleDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var s = await db.SaleInvoices.AsNoTracking().Include(x => x.Lines).ThenInclude(l => l.Batches).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw NotFound();
        if (!(await branches.GetAsync(ct)).Allows(s.BranchId)) throw NotFound();

        var customer = s.CustomerPartyId is { } cid
            ? await db.Parties.AsNoTracking().Where(x => x.Id == cid)
                .Select(x => new { x.Name, x.NameUr, x.LedgerAccountId, x.Phone, x.Address, x.City, x.CreditLimit, x.Ntn, x.Strn }).FirstAsync(ct)
            : null;
        var storeName = await db.Stores.Where(x => x.Id == s.StoreId).Select(x => x.Name).FirstAsync(ct);
        var branchName = await db.Branches.Where(b => b.Id == s.BranchId).Select(b => b.Name).FirstAsync(ct);
        var entryIds = new[] { s.JournalEntryId, s.ReceiptEntryId }.Where(x => x is not null).Select(x => x!.Value).ToList();
        var voucherNos = await db.JournalEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.VoucherNo, ct);
        var receivedName = s.ReceivedAccountId is { } ra ? await db.AccountNodes.Where(a => a.Id == ra).Select(a => a.Name).FirstOrDefaultAsync(ct) : null;

        var productIds = s.Lines.Select(l => l.ProductId).Distinct().ToList();
        var productRows = await (from pr in db.Products.AsNoTracking()
                                 join u in db.MeasureUnits on pr.BaseUnitId equals u.Id
                                 where productIds.Contains(pr.Id)
                                 select new { pr.Id, pr.Sku, pr.Name, pr.NameUr, pr.Type, BaseCode = u.Code }).ToDictionaryAsync(x => x.Id, ct);
        var unitIds = s.Lines.Select(l => l.ProductUnitId).Distinct().ToList();
        var unitCodes = await (from pu in db.ProductUnits.AsNoTracking()
                               join mu in db.MeasureUnits on pu.UnitId equals mu.Id into muj
                               from mu in muj.DefaultIfEmpty()
                               where unitIds.Contains(pu.Id)
                               select new { pu.Id, Code = pu.PackName ?? mu!.Code }).ToDictionaryAsync(u => u.Id, u => u.Code, ct);
        var batchIds = s.Lines.SelectMany(l => l.Batches.Select(b => b.BatchId)).Concat(s.Lines.Where(l => l.BatchId is not null).Select(l => l.BatchId!.Value))
            .Distinct().ToList();
        var batchNos = await db.StockBatches.AsNoTracking().Where(b => batchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.BatchNo, ct);

        decimal? outstanding = null, balance = null;
        if (customer is not null)
        {
            if (s.Status == SaleStatus.Posted)
                outstanding = (await receivables.OutstandingBySaleAsync([customer.LedgerAccountId], ct)).GetValueOrDefault(s.Id);
            balance = await BalanceBeforeAsync(customer.LedgerAccountId, s, ct);
        }
        else if (s.Status == SaleStatus.Posted)
        {
            outstanding = 0;
        }

        var variants = await db.VariantLabelsAsync(s.Lines.Select(l => l.VariantId), ct);
        var lines = s.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var pr = productRows[l.ProductId];
            var v = variants[l.VariantId];
            return new SaleLineItem(l.Id, l.LineNo, l.ProductId, pr.Sku, pr.Name, pr.NameUr, pr.Type, l.ProductUnitId, unitCodes.GetValueOrDefault(l.ProductUnitId, "?"),
                l.Qty, l.Factor, l.BaseQty, pr.BaseCode, l.Rate, l.DiscountPercent, l.DiscountAmount, l.Amount, l.BatchId,
                l.BatchId is { } bid ? batchNos.GetValueOrDefault(bid) : null, l.CostAmount, l.CostAmount is { } c ? l.Amount - c : null, l.Notes,
                l.Batches.Select(b => new SaleLineBatchItem(b.BatchId, batchNos.GetValueOrDefault(b.BatchId, "?"), b.BaseQty, b.UnitCost, b.Value)).ToList(),
                v.Id, v.Sku, v.Name, l.TaxPercent, l.TaxAmount);
        }).ToList();

        return new SaleDetail(s.Id, s.Status, s.InvoiceNo, s.Date, s.CustomerPartyId, customer?.Name ?? s.WalkInName ?? WalkInLabel, customer?.NameUr,
            customer?.LedgerAccountId, customer?.Phone ?? s.WalkInPhone, customer is null ? null : JoinAddress(customer.Address, customer.City),
            s.WalkInName, s.WalkInPhone, s.PriceList, s.DueDate, s.CustomerRef, s.BiltyNo, s.VehicleNo, s.Notes, s.BranchId, branchName, s.StoreId, storeName,
            s.Subtotal, s.Discount, s.Freight, s.Total, s.ReceivedAmount, s.ReceivedAccountId, receivedName, s.CostTotal, Profit(s), outstanding, balance,
            customer?.CreditLimit, s.JournalEntryId, s.JournalEntryId is { } je ? voucherNos.GetValueOrDefault(je) : null, s.ReceiptEntryId,
            s.ReceiptEntryId is { } re ? voucherNos.GetValueOrDefault(re) : null, s.PostedAt, s.CancelDate, s.CancelReason, s.CreatedAt, lines, s.TaxTotal, customer?.Ntn, customer?.Strn);
    }

    /// <summary>
    /// What posting this invoice would do, without writing: each line's FIFO cost and profit, a short line, a line below cost,
    /// the customer's balance and credit limit. Lines of the same product share the stock in order.
    /// </summary>
    public async Task<SalePreview> PreviewAsync(SaveSaleCommand c, CancellationToken ct = default)
    {
        var draft = new SaleInvoice { Id = Guid.Empty };
        await FillAsync(draft, c, ct);
        var rules = await settings.GetAsync(ct);
        var warnings = new List<string>();
        var blocked = false;

        var used = new Dictionary<Guid, decimal>();   // batch → base qty already taken by earlier lines
        var balances = new Dictionary<Guid, IReadOnlyList<BatchBalance>>();
        var lines = new List<SalePreviewLine>();
        var productIds = draft.Lines.Select(l => l.ProductId).Distinct().ToList();
        var names = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var services = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id) && p.Type == ProductType.Service).Select(p => p.Id).ToListAsync(ct);
        foreach (var l in draft.Lines.OrderBy(x => x.LineNo))
        {
            if (services.Contains(l.ProductId))
            {
                lines.Add(new SalePreviewLine(l.LineNo, l.BaseQty, 0, l.Amount, false, l.BaseQty, false));   // a service: no stock, no cost
                continue;
            }
            if (!balances.TryGetValue(l.VariantId, out var stock))
                balances[l.VariantId] = stock = (await ledger.IssuableAsync(draft.StoreId, l.ProductId, l.VariantId, ct)).Batches;
            var candidates = stock.Where(b => l.BatchId is null || b.BatchId == l.BatchId).ToList();
            var available = candidates.Sum(b => b.Qty - used.GetValueOrDefault(b.BatchId));
            if (available < l.BaseQty)
            {
                lines.Add(new SalePreviewLine(l.LineNo, l.BaseQty, null, null, true, available, false));
                warnings.Add($"{names[l.ProductId]}: only {available:0.###} in stock, {l.BaseQty:0.###} needed.");
                blocked = true;
                continue;
            }
            var left = l.BaseQty;
            var cost = 0m;
            foreach (var b in candidates)
            {
                if (left <= 0) break;
                var free = b.Qty - used.GetValueOrDefault(b.BatchId);
                if (free <= 0) continue;
                var take = Math.Min(left, free);
                cost += take == b.Qty ? b.Value : Money(take * b.UnitCost);
                used[b.BatchId] = used.GetValueOrDefault(b.BatchId) + take;
                left -= take;
            }
            var below = l.Amount < cost;
            if (below)
            {
                warnings.Add($"{names[l.ProductId]} is sold below its cost ({cost:N0} cost, {l.Amount:N0} sale).");
                if (rules.BelowCost == SaleRuleMode.Block) blocked = true;
            }
            lines.Add(new SalePreviewLine(l.LineNo, l.BaseQty, cost, l.Amount - cost, false, available, below));
        }

        var totalCost = lines.All(x => x.Cost is not null) ? lines.Sum(x => x.Cost!.Value) : (decimal?)null;
        decimal? balance = null, newBalance = null, limit = null;
        if (draft.CustomerPartyId is { } cid)
        {
            var customer = await db.Parties.AsNoTracking().Where(p => p.Id == cid).Select(p => new { p.LedgerAccountId, p.CreditLimit }).FirstAsync(ct);
            balance = await BalanceAsync(customer.LedgerAccountId, ct);
            newBalance = balance + draft.Total - draft.ReceivedAmount;
            limit = customer.CreditLimit;
            if (OverLimit(limit, newBalance.Value))
            {
                warnings.Add($"The customer's balance goes to {newBalance:N0}, past the credit limit of {limit:N0}.");
                if (rules.CreditLimit == SaleRuleMode.Block) blocked = true;
            }
        }
        return new SalePreview(draft.Subtotal, draft.Total, totalCost, totalCost is { } tc ? draft.Subtotal - draft.Discount - tc : null,
            balance, newBalance, limit, lines, warnings, blocked, draft.TaxTotal);
    }

    // ------------------------------------------------------------------ drafts

    public Task<Guid> CreateAsync(SaveSaleCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var s = new SaleInvoice { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await FillAsync(s, c, ct);
        db.SaleInvoices.Add(s);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.SaleSaved, s, ct);
        return s.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveSaleCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var s = await DraftForWriteAsync(id, ct);
        db.SaleLines.RemoveRange(s.Lines);
        await db.SaveChangesAsync(ct);   // old lines out first: the new ones reuse their line numbers
        s.Lines.Clear();
        await FillAsync(s, c, ct);
        db.SaleLines.AddRange(s.Lines);
        s.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.SaleSaved, s, ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var s = await DraftForWriteAsync(id, ct);
        db.SaleInvoices.Remove(s);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.SaleDeleted, s, ct);
    }, ct);

    // ------------------------------------------------------------------ post

    public Task PostAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var s = await DraftForWriteAsync(id, ct);
        await fiscal.EnsureOpenAsync(s.Date, ct);
        // Customer, products, units and accounts are checked again: they may have changed since the draft was saved.
        await FillAsync(s, ToCommand(s), ct, refill: false);
        var store = await stores.ForWriteAsync(s.StoreId, ct);
        var rules = await settings.GetAsync(ct);
        var customer = s.CustomerPartyId is { } cid ? await CustomerAsync(cid, store.BranchId, ct) : null;

        if (customer is not null)
        {
            // Two invoices for one customer at once must not both pass the limit on the old balance.
            if (rules.CreditLimit == SaleRuleMode.Block) await AccountsLock.AcquireAsync(db, TenantId, $"party:{customer.Id:N}", ct);
            var newBalance = await BalanceAsync(customer.LedgerAccountId, ct) + s.Total - s.ReceivedAmount;
            if (rules.CreditLimit == SaleRuleMode.Block && OverLimit(customer.CreditLimit, newBalance))
                throw new ProblemException(409, SalesErrors.OverCreditLimit,
                    $"{customer.Name}'s balance would go to {newBalance:N0}, past the credit limit of {customer.CreditLimit:N0}. Take a payment first or raise the limit.");
        }

        var number = await series.NextAsync(DocumentTypes.SaleInvoice, store.BranchId, s.Date, ct);
        (s.Number, s.InvoiceNo) = (number.Number, number.Text);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            throw new ProblemException(409, SalesErrors.Invalid, $"Number {s.InvoiceNo} is already used. Check the series in Settings → Series setup.");
        }

        // Stock out, FIFO or from the named batch; each line's cost is what its batches gave.
        var productIds = s.Lines.Select(l => l.ProductId).Distinct().ToList();
        var types = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Type, p.Name }, ct);
        var costs = new List<(ProductType Type, decimal Value)>();
        await ledger.LockProductsAsync(productIds, ct);
        foreach (var line in s.Lines.OrderBy(l => l.LineNo))
        {
            if (types[line.ProductId].Type == ProductType.Service)
            {
                line.CostAmount = 0;   // a service takes no stock
                continue;
            }
            var parts = await ledger.IssueAsync(new StockIssue(store.Id, line.ProductId, line.BaseQty, s.Date, StockDocTypes.Sale, s.Id, line.Id, s.InvoiceNo,
                line.BatchId, line.VariantId), ct);
            foreach (var part in parts)
                db.SaleLineBatches.Add(new SaleLineBatch
                {
                    Id = Uuid.New(), SaleLineId = line.Id, BatchId = part.BatchId, BaseQty = part.Qty, UnitCost = part.UnitCost, Value = part.Value,
                });
            line.CostAmount = parts.Sum(p => p.Value);
            if (rules.BelowCost == SaleRuleMode.Block && line.Amount < line.CostAmount)
                throw new ProblemException(409, SalesErrors.BelowCost,
                    $"{types[line.ProductId].Name} is sold below its cost ({line.CostAmount:N0} cost, {line.Amount:N0} sale). Change the rate, or allow it in Sales settings.");
            costs.Add((types[line.ProductId].Type, line.CostAmount.Value));
        }
        s.CostTotal = costs.Sum(c => c.Value);

        // The sale voucher: the bill and its cost in one entry.
        var bill = customer?.LedgerAccountId ?? (await ReceivedIntoAsync(s.ReceivedAccountId, ct)).Id;
        var who = customer?.Name ?? s.WalkInName ?? WalkInLabel;
        var post = new List<PostLine>();
        if (s.Total > 0) post.Add(PostLine.Dr(bill, s.Total, $"Invoice {s.InvoiceNo}"));
        var discounts = s.Lines.Sum(l => l.DiscountAmount) + s.Discount;
        if (discounts > 0) post.Add(PostLine.Dr((await mappings.ResolveAsync(AccountMappingKeys.DiscountAllowed, ct)).Id, discounts, "Discount"));
        foreach (var g in s.Lines.GroupBy(l => types[l.ProductId].Type == ProductType.Scrap))
        {
            var gross = g.Sum(l => l.Amount + l.DiscountAmount);
            if (gross > 0) post.Add(PostLine.Cr((await mappings.ResolveAsync(g.Key ? AccountMappingKeys.ScrapSales : AccountMappingKeys.SalesIncome, ct)).Id, gross, "Sale"));
        }
        if (s.Freight > 0) post.Add(PostLine.Cr((await mappings.ResolveAsync(AccountMappingKeys.FreightOut, ct)).Id, s.Freight, "Freight charged"));
        if (s.TaxTotal > 0) post.Add(PostLine.Cr((await mappings.ResolveAsync(AccountMappingKeys.OutputTax, ct)).Id, s.TaxTotal, "Sales tax"));
        foreach (var g in costs.GroupBy(c => c.Type == ProductType.Scrap))
        {
            var sum = g.Sum(c => c.Value);
            if (sum > 0) post.Add(PostLine.Dr((await mappings.ResolveAsync(g.Key ? AccountMappingKeys.ScrapCost : AccountMappingKeys.Cogs, ct)).Id, sum, "Cost of goods sold"));
        }
        foreach (var g in costs.GroupBy(c => StockAccounts.KeyFor(c.Type)))
        {
            var sum = g.Sum(c => c.Value);
            if (sum > 0) post.Add(PostLine.Cr((await mappings.ResolveAsync(g.Key, ct)).Id, sum, "Stock sold"));
        }
        if (post.Count > 0)
        {
            var narration = $"Sale {s.InvoiceNo} to {who}" + (s.CustomerRef is { } r ? $", order {r}" : "");
            s.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Sale, store.BranchId, s.Date, narration, post,
                Reference: s.InvoiceNo, SourceType: VoucherSources.Sale, SourceId: s.Id), ct);
        }

        // Received now from a credit customer: its own receipt voucher.
        if (customer is not null && s.ReceivedAmount > 0)
        {
            var account = await ReceivedIntoAsync(s.ReceivedAccountId, ct);
            var type = account.Type == AccountType.Cash ? VoucherTypes.CashReceipt : VoucherTypes.BankReceipt;
            s.ReceiptEntryId = await posting.PostAsync(new PostVoucherCommand(type, store.BranchId, s.Date, $"Received on invoice {s.InvoiceNo} from {customer.Name}",
                [PostLine.Dr(account.Id, s.ReceivedAmount, $"Received on {s.InvoiceNo}"), PostLine.Cr(customer.LedgerAccountId, s.ReceivedAmount, $"Received on {s.InvoiceNo}")],
                Reference: s.InvoiceNo, SourceType: VoucherSources.Sale, SourceId: s.Id), ct);
        }

        s.Status = SaleStatus.Posted;
        (s.PostedAt, s.PostedByUserId) = (clock.UtcNow, ActorId);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.SalePosted, s, ct);
    }, ct);

    /// <summary>Save the draft and post it in one go ("Save and post").</summary>
    public Task<Guid> CreateAndPostAsync(SaveSaleCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var id = await CreateAsync(c, ct);
        await PostAsync(id, ct);
        return id;
    }, ct);

    // ------------------------------------------------------------------ cancel

    public Task CancelAsync(Guid id, DateOnly date, string reason, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Invalid("Say why it is cancelled.");
        await AccountsLock.AcquireAsync(db, TenantId, $"sale:{id:N}", ct);
        var s = await db.SaleInvoices.Include(x => x.Lines).ThenInclude(l => l.Batches).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(s.BranchId, ct);
        if (s.Status != SaleStatus.Posted) throw Invalid("Only a posted invoice can be cancelled.");
        if (date < s.Date) throw Invalid("The cancel date cannot be before the invoice date.");
        await fiscal.EnsureOpenAsync(date, ct);

        var batchIds = s.Lines.SelectMany(l => l.Batches).Select(b => b.BatchId).Distinct().ToList();
        var batches = await db.StockBatches.AsNoTracking().Where(b => batchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        await ledger.LockProductsAsync(s.Lines.Select(l => l.ProductId), ct);
        foreach (var line in s.Lines.OrderBy(l => l.LineNo))
        {
            var parts = line.Batches.Select(b => new StockPart(b.BatchId, batches[b.BatchId].BatchNo, batches[b.BatchId].ReceivedDate, b.BaseQty, b.UnitCost, b.Value)).ToList();
            await ledger.MoveInAsync(s.StoreId, line.ProductId, parts, date, StockDocTypes.SaleCancel, s.Id, line.Id, s.InvoiceNo, ct);
        }
        if (s.ReceiptEntryId is { } rec) await posting.ReverseAsync(rec, date, $"Invoice {s.InvoiceNo} cancelled: {reason.Trim()}", ct);
        if (s.JournalEntryId is { } je) await posting.ReverseAsync(je, date, $"Invoice {s.InvoiceNo} cancelled: {reason.Trim()}", ct);

        s.Status = SaleStatus.Cancelled;
        (s.CancelDate, s.CancelReason, s.UpdatedAt) = (date, reason.Trim(), clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.SaleCancelled, s, ct);
    }, ct);

    // ------------------------------------------------------------------ helpers

    /// <param name="refill">False = check only (posting a saved draft): the lines and totals stay as saved.</param>
    private async Task FillAsync(SaleInvoice s, SaveSaleCommand c, CancellationToken ct, bool refill = true)
    {
        var store = await stores.ForWriteAsync(c.StoreId, ct);
        var customer = c.CustomerPartyId is { } cid ? await CustomerAsync(cid, store.BranchId, ct) : null;
        if (c.Discount < 0 || c.Freight < 0 || c.ReceivedAmount < 0) throw Invalid("Amounts cannot be below 0.");
        if (c.DueDate is { } due && due < c.Date) throw Invalid("The due date cannot be before the invoice date.");
        if (!Enum.IsDefined(c.PriceList)) throw Invalid("Choose a price list.");
        var lines = await ResolveLinesAsync(c.Lines, store.BranchId, ct);
        if (!refill) return;

        (s.BranchId, s.StoreId, s.CustomerPartyId, s.Date, s.PriceList) = (store.BranchId, store.Id, customer?.Id, c.Date, c.PriceList);
        (s.WalkInName, s.WalkInPhone) = customer is null ? (Clean(c.WalkInName), Clean(c.WalkInPhone)) : (null, null);
        (s.CustomerRef, s.BiltyNo, s.VehicleNo, s.Notes) = (Clean(c.CustomerRef), Clean(c.BiltyNo), Clean(c.VehicleNo), Clean(c.Notes));
        s.DueDate = customer is null ? null : c.DueDate ?? (customer.CreditDays is > 0 ? c.Date.AddDays(customer.CreditDays.Value) : null);
        (s.Discount, s.Freight) = (Money(c.Discount), Money(c.Freight));

        var taxRate = await tax.RateOnAsync(c.Date, ct);
        // Price policy with fixed rates: a line of a listed item sells at the policy rate × its unit's factor.
        var policy = customer is null ? null : await policies.LookupAsync(customer.Id, c.Date, ct);
        var no = 0;
        foreach (var l in lines)
        {
            if (policy is { VersionNo: not null, AllowManualRate: false } && policy.Rates.TryGetValue(l.Product.Id, out var fixedRate)
                && Math.Abs(Money(fixedRate * l.Factor) - Money(l.Input.Rate)) > 0.01m)
                throw Invalid($"{l.Product.Name}: the price policy fixes its rate at {Money(fixedRate * l.Factor):N2} per {l.Unit.Code}.");
            var gross = Money(l.Input.Qty * l.Input.Rate);
            var percent = l.Input.DiscountAmount is null ? Math.Round(l.Input.DiscountPercent ?? 0, 2) : 0;
            var discount = l.Input.DiscountAmount is { } d ? Money(d) : Money(gross * percent / 100);
            if (percent is < 0 or > 100 || discount < 0 || discount > gross) throw Invalid($"{l.Product.Name}: the discount must be between 0 and the line amount.");
            s.Lines.Add(new SaleLine
            {
                Id = Uuid.New(), SaleInvoiceId = s.Id, LineNo = ++no, ProductId = l.Product.Id, VariantId = l.Variant.Id,
                ProductUnitId = l.Unit.Id, Qty = l.Input.Qty,
                Factor = l.Factor, BaseQty = l.BaseQty, Rate = l.Input.Rate, DiscountPercent = percent, DiscountAmount = discount,
                Amount = gross - discount, BatchId = l.Input.BatchId, Notes = Clean(l.Input.Notes),
                TaxPercent = TaxService.PercentFor(taxRate, l.Product.TaxPercent),
            });
        }
        s.Subtotal = s.Lines.Sum(l => l.Amount);
        if (s.Discount > s.Subtotal) throw Invalid("The bill discount cannot be more than the lines' total.");
        var taxes = TaxService.LineTaxes(s.Lines.Select(l => (l.Amount, l.TaxPercent)).ToList(), s.Discount);
        for (var i = 0; i < s.Lines.Count; i++) s.Lines[i].TaxAmount = taxes[i];
        s.TaxTotal = taxes.Sum();
        s.Total = s.Subtotal - s.Discount + s.Freight + s.TaxTotal;

        // A walk-in customer pays the whole bill; the server's total wins, as the screen cannot know the tax for sure.
        s.ReceivedAmount = customer is null ? s.Total : Money(c.ReceivedAmount);
        if (customer is not null && s.ReceivedAmount > s.Total)
        {
            throw Invalid("Received now cannot be more than the bill total. Take an advance from Cash & bank.");
        }
        s.ReceivedAccountId = s.ReceivedAmount > 0 || customer is null ? (await ReceivedIntoAsync(c.ReceivedAccountId, ct)).Id : null;
    }

    private sealed record ResolvedLine(SaleLineInput Input, ProductDetail Product, ProductUnitItem Unit, decimal BaseQty, ProductVariantItem Variant, decimal Factor);

    private async Task<IReadOnlyList<ResolvedLine>> ResolveLinesAsync(IReadOnlyList<SaleLineInput> inputs, Guid branchId, CancellationToken ct)
    {
        if (inputs.Count == 0) throw Invalid("Add at least one product.");
        if (inputs.Count > MaxLines) throw Invalid($"An invoice can have up to {MaxLines} lines.");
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
            if (i.BatchId is { } b && !await db.StockBatches.AnyAsync(x => x.Id == b && x.ProductId == p.Id && x.VariantId == variant.Id, ct))
                throw Invalid($"{p.Name}: choose one of its batches{(variant.Name is { } vn ? $" ({vn})" : "")}.");
            var factor = ProductService.FactorFor(p, unit, variant);
            var baseQty = Math.Round(i.Qty * factor, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
            if (baseQty == 0) throw Invalid($"{p.Name}: the quantity is too small for its base unit.");
            result.Add(new ResolvedLine(i, p, unit, baseQty, variant, factor));
        }
        return result;
    }

    private static SaveSaleCommand ToCommand(SaleInvoice s) => new(
        s.CustomerPartyId, s.WalkInName, s.WalkInPhone, s.StoreId, s.Date, s.PriceList, s.DueDate, s.CustomerRef, s.BiltyNo, s.VehicleNo, s.Notes,
        s.Discount, s.Freight, s.ReceivedAmount, s.ReceivedAccountId,
        s.Lines.OrderBy(l => l.LineNo).Select(l => new SaleLineInput(l.ProductId, l.ProductUnitId, l.Qty, l.Rate, l.DiscountPercent, l.DiscountAmount, l.BatchId, l.Notes, l.VariantId))
            .ToList());

    private async Task<Party> CustomerAsync(Guid partyId, Guid branchId, CancellationToken ct)
    {
        var c = await db.Parties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == partyId, ct) ?? throw Invalid("Choose the customer from the list.");
        if ((c.Roles & PartyRoles.Customer) == 0) throw Invalid($"{c.Name} is not a customer. Tick Customer on the party first.");
        if (!c.IsActive) throw Invalid($"{c.Name} is switched off.");
        if (c.BranchId is { } b && b != branchId) throw Invalid($"{c.Name} belongs to another branch.");
        return c;
    }

    private async Task<AccountNode> ReceivedIntoAsync(Guid? accountId, CancellationToken ct)
    {
        if (accountId is not { } id) throw Invalid("Choose the cash or bank account it was received into.");
        var account = await db.AccountNodes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null || account.Type is not (AccountType.Cash or AccountType.Bank) || !account.IsPostable)
            throw Invalid("Received into must be a cash or bank account.");
        if (!account.IsActive || account.IsFrozen) throw Invalid($"{account.Name} is switched off or frozen.");
        return account;
    }

    private async Task<SaleInvoice> DraftForWriteAsync(Guid id, CancellationToken ct)
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"sale:{id:N}", ct);   // two clicks must not post it twice
        var s = await db.SaleInvoices.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(s.BranchId, ct);
        if (s.Status != SaleStatus.Draft) throw Invalid("A posted invoice cannot be changed. Cancel it and enter it again.");
        return s;
    }

    /// <summary>The customer's balance now (debit = owes us), every branch: the credit limit is one limit.</summary>
    private Task<decimal> BalanceAsync(Guid accountId, CancellationToken ct) =>
        db.JournalLines.AsNoTracking().Where(l => l.AccountId == accountId).SumAsync(l => l.Debit - l.Credit, ct);

    /// <summary>Posted: the balance just before this invoice's own vouchers. Draft: the balance now.</summary>
    private async Task<decimal> BalanceBeforeAsync(Guid accountId, SaleInvoice s, CancellationToken ct)
    {
        if (s.Status == SaleStatus.Draft || s.PostedAt is not { } at) return await BalanceAsync(accountId, ct);
        var own = new[] { s.JournalEntryId, s.ReceiptEntryId }.Where(x => x is not null).Select(x => x!.Value).ToList();
        return await (from l in db.JournalLines.AsNoTracking()
                      join e in db.JournalEntries on l.JournalEntryId equals e.Id
                      where l.AccountId == accountId && !own.Contains(e.Id) && e.CreatedAt < at
                      select l.Debit - l.Credit).SumAsync(ct);
    }

    private static bool OverLimit(decimal? limit, decimal newBalance) => limit is > 0 && newBalance > limit.Value;

    private static decimal? Profit(SaleInvoice s) => s.Status == SaleStatus.Posted && s.CostTotal is { } c ? s.Subtotal - s.Discount - c : null;

    private static string? JoinAddress(string? address, string? city) =>
        string.Join(", ", new[] { address, city }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } a ? a : null;

    private Task AuditAsync(string action, SaleInvoice s, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, ActorId, "SaleInvoice", s.Id,
            new { s.Status, s.InvoiceNo, s.Date, s.CustomerPartyId, s.WalkInName, s.Total, s.ReceivedAmount, s.CostTotal, lines = s.Lines.Count, s.CancelReason }), ct);

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(SalesErrors.Invalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(SalesErrors.NotFound, "Invoice not found.");
}
