using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Purchasing;
using EAS.PropertyERP.Modules.Sales;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Search;

/// <summary>One record found: its number or name, what kind it is, who it is for, and the page that opens it.</summary>
public sealed record SearchHit(Guid Id, string Title, string? Type, string? Subtitle, DateOnly? Date, decimal? Amount, string? Status, string Link, bool Exact);

/// <summary>The records of one kind that match, newest first (exact numbers first), and how many there are in all.</summary>
public sealed record SearchGroup(string Kind, string Label, int Count, IReadOnlyList<SearchHit> Hits);

/// <summary>Exact: the page to open straight away when the text is one record's full number (a scanned bill), else null.</summary>
public sealed record SearchResult(string Term, string? Exact, IReadOnlyList<SearchGroup> Groups);

/// <summary>
/// What to find. Q: a number, name, phone, SKU or barcode (may be empty when a filter is set). Kind: one group only.
/// Status: Draft, Posted or Cancelled. Due: Unpaid or Overdue (sales and purchases). Mine: made by the signed-in user.
/// Dates and amounts only fit documents, so they leave parties and products out.
/// </summary>
public sealed record SearchFilter(
    string? Q, string? Kind = null, DateOnly? From = null, DateOnly? To = null, string? Status = null, string? Due = null, bool Mine = false,
    decimal? Min = null, decimal? Max = null, int Take = 5)
{
    public bool Filtered => From is not null || To is not null || Status is not null || Due is not null || Mine || Min is not null || Max is not null;
}

/// <summary>
/// The top bar's record search: documents by number (and party, reference, bilty, vehicle), parties by name or phone,
/// products by SKU, name or barcode; narrowed by date, status, what is still owed, who made it and the amount.
/// Each kind only when its module is on and the user may view it, in their branches.
/// </summary>
public sealed class SearchService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, IPermissionService permissions, ITenantModules modules, IClock clock,
    ReceivablesService receivables, PayablesService payables)
{
    public const int MinLength = 2;
    public const int MaxTake = 200;

    // INV-2627-00004, SRT-00012, CRV-2627-00042: a prefix, a dash, ending in a digit.
    private static readonly Regex DocNumber = new(@"^[A-Za-z]{2,6}-[A-Za-z0-9-]*\d$", RegexOptions.Compiled);

    /// <summary>
    /// What to look for. A scanned invoice QR reads "EAS Universal INV-2627-00004 12,345.00": take the document number out of it.
    /// </summary>
    public static string Term(string? q)
    {
        var text = (q ?? "").Trim();
        if (text.Length > 100) text = text[..100];
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length > 1 && tokens.FirstOrDefault(DocNumber.IsMatch) is { } number ? number : text;
    }

    public async Task<SearchResult> SearchAsync(SearchFilter f, CancellationToken ct = default)
    {
        var t = Term(f.Q);
        if (t.Length < MinLength && !f.Filtered) return new SearchResult(t, null, []);
        var c = new Ctx(t.Length >= MinLength ? t : null, f, Math.Clamp(f.Take, 1, MaxTake),
            tenant.UserId ?? throw new TenantContextMissingException(), (await branches.GetAsync(ct)).VisibleIds, BusinessDate.Of(clock.UtcNow));
        var tenantId = tenant.TenantId ?? throw new TenantContextMissingException();
        var granted = await permissions.GetAsync(tenantId, c.UserId, ct);
        var enabled = await modules.EnabledAsync(tenantId, ct);
        // Dates and amounts belong to documents; Due only to bills.
        var dated = f.From is not null || f.To is not null || f.Min is not null || f.Max is not null;
        bool May(string module, string permission, string key, bool fits = true) =>
            (f.Kind is null || f.Kind == key) && enabled.Contains(module) && granted.Contains(permission) && fits;
        bool Has<TEnum>(out TEnum? value) where TEnum : struct, Enum
        {
            value = null;
            if (f.Status is null) return true;
            if (char.IsDigit(f.Status[0]) || !Enum.TryParse<TEnum>(f.Status, true, out var v)) return false;
            value = v;
            return true;
        }

        var (saleOk, orderOk, voucherOk, chequeOk) =
            (Has<SaleStatus>(out var saleStatus), Has<PurchaseOrderStatus>(out var orderStatus), Has<JournalStatus>(out var voucherStatus), Has<ChequeStatus>(out var chequeStatus));
        var purchaseOk = Has<PurchaseStatus>(out var purchaseStatus);
        var groups = new List<SearchGroup>();
        // One after another: a DbContext runs one query at a time.
        // Returns are their own groups: goods back are not sales or purchases. Nothing is owed on a return.
        if (May(ErpModules.Sales, Permissions.Sales.View, "sales", saleOk))
            groups.Add(await SalesAsync(c, saleStatus, returns: false, ct));
        if (May(ErpModules.Sales, Permissions.Sales.View, "returns", saleOk && f.Due is null))
            groups.Add(await SalesAsync(c, saleStatus, returns: true, ct));
        if (May(ErpModules.Purchasing, Permissions.Purchases.View, "purchases", purchaseOk))
            groups.Add(await PurchasesAsync(c, purchaseStatus, returns: false, ct));
        if (May(ErpModules.Purchasing, Permissions.Purchases.View, "purchase-returns", purchaseOk && f.Due is null))
            groups.Add(await PurchasesAsync(c, purchaseStatus, returns: true, ct));
        if (May(ErpModules.Purchasing, Permissions.Purchases.View, "orders", f.Due is null && orderOk))
            groups.Add(await OrdersAsync(c, orderStatus, ct));
        if (May(ErpModules.Stock, Permissions.Stock.View, "stock", f.Due is null && f.Status is null or "Posted"))
            groups.Add(await StockAsync(c, ct));
        if (May(ErpModules.Accounts, Permissions.Vouchers.View, "vouchers", f.Due is null && voucherOk))
            groups.Add(await VouchersAsync(c, voucherStatus, ct));
        if (May(ErpModules.Accounts, Permissions.Vouchers.View, "cheques", f.Due is null && chequeOk))
            groups.Add(await ChequesAsync(c, chequeStatus, ct));
        if (May(ErpModules.Accounts, Permissions.Parties.View, "parties", !dated && f.Due is null && f.Status is null))
            groups.Add(await PartiesAsync(c, ct));
        if (May(ErpModules.Products, Permissions.Products.View, "products", !dated && f.Due is null && f.Status is null))
            groups.Add(await ProductsAsync(c, ct));

        var found = groups.Where(g => g.Count > 0).ToList();
        var exact = found.SelectMany(g => g.Hits).Where(h => h.Exact).Take(2).ToList();
        return new SearchResult(c.Text ?? "", exact.Count == 1 ? exact[0].Link : null, found);
    }

    /// <summary>One search: the text (null = filters only), the filter, the page size, who asks, their branches and today.</summary>
    private sealed record Ctx(string? Text, SearchFilter F, int Take, Guid UserId, IReadOnlyList<Guid> Visible, DateOnly Today);

    private static async Task<SearchGroup> GroupAsync<T>(string kind, string label, IQueryable<T> matches, int take, Func<T, SearchHit> hit, CancellationToken ct)
    {
        var count = await matches.CountAsync(ct);
        var rows = count == 0 ? [] : await matches.Take(take).ToListAsync(ct);
        return new SearchGroup(kind, label, count, rows.Select(hit).ToList());
    }

    /// <summary>Posted bills still owed something (Unpaid), and of those the ones past their due date (Overdue).</summary>
    private async Task<List<Guid>> OwedSalesAsync(Ctx c, CancellationToken ct)
    {
        var accounts = await (from s in db.SaleInvoices.AsNoTracking()
                              join p in db.Parties.AsNoTracking() on s.CustomerPartyId equals p.Id
                              where c.Visible.Contains(s.BranchId) && s.Status == SaleStatus.Posted
                              select p.LedgerAccountId).Distinct().ToListAsync(ct);
        var owed = accounts.Count == 0 ? new Dictionary<Guid, decimal>() : await receivables.OutstandingBySaleAsync(accounts, ct);
        return owed.Where(x => x.Value > 0).Select(x => x.Key).ToList();
    }

    private async Task<List<Guid>> OwedPurchasesAsync(Ctx c, CancellationToken ct)
    {
        var accounts = await (from x in db.Purchases.AsNoTracking()
                              join p in db.Parties.AsNoTracking() on x.VendorPartyId equals p.Id
                              where c.Visible.Contains(x.BranchId) && x.Status == PurchaseStatus.Posted
                              select p.LedgerAccountId).Distinct().ToListAsync(ct);
        var owed = accounts.Count == 0 ? new Dictionary<Guid, decimal>() : await payables.OutstandingByPurchaseAsync(accounts, ct);
        return owed.Where(x => x.Value > 0).Select(x => x.Key).ToList();
    }

    private async Task<SearchGroup> SalesAsync(Ctx c, SaleStatus? status, bool returns, CancellationToken ct)
    {
        var (t, f) = (c.Text, c.F);
        var kind = returns ? SaleKind.Return : SaleKind.Invoice;
        var q = db.SaleInvoices.AsNoTracking().Where(s => c.Visible.Contains(s.BranchId) && s.Kind == kind);
        if (t is not null)
            q = q.Where(s => s.InvoiceNo!.Contains(t) || s.WalkInName!.Contains(t) || s.WalkInPhone!.Contains(t) || s.CustomerRef!.Contains(t)
                             || s.BiltyNo!.Contains(t) || s.VehicleNo!.Contains(t)
                             || db.Parties.Any(p => p.Id == s.CustomerPartyId && (p.Name.Contains(t) || p.Phone!.Contains(t))));
        if (status is { } st) q = q.Where(s => s.Status == st);
        if (f.From is { } from) q = q.Where(s => s.Date >= from);
        if (f.To is { } to) q = q.Where(s => s.Date <= to);
        if (f.Min is { } min) q = q.Where(s => s.Total >= min);
        if (f.Max is { } max) q = q.Where(s => s.Total <= max);
        if (f.Mine) q = q.Where(s => s.CreatedByUserId == c.UserId);
        if (f.Due is not null)
        {
            var owed = await OwedSalesAsync(c, ct);
            q = q.Where(s => owed.Contains(s.Id));
            if (f.Due == "Overdue") q = q.Where(s => s.DueDate != null && s.DueDate < c.Today);
        }
        var rows = from s in q
                   join p in db.Parties.AsNoTracking() on s.CustomerPartyId equals p.Id into pj
                   from p in pj.DefaultIfEmpty()
                   orderby (t != null && s.InvoiceNo == t) descending, s.Date descending, s.CreatedAt descending
                   select new { s.Id, s.InvoiceNo, s.Kind, s.Status, Party = p != null ? p.Name : s.WalkInName, s.Date, s.Total, Exact = t != null && s.InvoiceNo == t };
        return await GroupAsync(returns ? "returns" : "sales", returns ? "Sales returns" : "Sales", rows, c.Take, r => new SearchHit(r.Id, r.InvoiceNo ?? "Draft", r.Kind == SaleKind.Return ? "Return" : "Invoice",
            r.Party ?? "Walk-in", r.Date, r.Total, r.Status.ToString(), $"/app/sales/{(r.Kind == SaleKind.Return ? "returns" : "invoices")}/{r.Id}", r.Exact), ct);
    }

    private static readonly Dictionary<PurchaseKind, (string Path, string Type)> PurchasePaths = new()
    {
        [PurchaseKind.Direct] = ("purchases", "Purchase"), [PurchaseKind.Grn] = ("grns", "GRN"),
        [PurchaseKind.Bill] = ("bills", "Bill"), [PurchaseKind.Return] = ("returns", "Return"),
    };

    private async Task<SearchGroup> PurchasesAsync(Ctx c, PurchaseStatus? status, bool returns, CancellationToken ct)
    {
        var (t, f) = (c.Text, c.F);
        var q = db.Purchases.AsNoTracking().Where(x => c.Visible.Contains(x.BranchId) && (x.Kind == PurchaseKind.Return) == returns);
        if (t is not null)
            q = q.Where(x => x.PurchaseNo!.Contains(t) || x.VendorBillNo!.Contains(t) || x.BiltyNo!.Contains(t) || x.VehicleNo!.Contains(t)
                             || x.GatePassNo!.Contains(t) || db.Parties.Any(p => p.Id == x.VendorPartyId && (p.Name.Contains(t) || p.Phone!.Contains(t))));
        if (status is { } st) q = q.Where(x => x.Status == st);
        if (f.From is { } from) q = q.Where(x => x.Date >= from);
        if (f.To is { } to) q = q.Where(x => x.Date <= to);
        if (f.Min is { } min) q = q.Where(x => x.Total >= min);
        if (f.Max is { } max) q = q.Where(x => x.Total <= max);
        if (f.Mine) q = q.Where(x => x.CreatedByUserId == c.UserId);
        if (f.Due is not null)
        {
            var owed = await OwedPurchasesAsync(c, ct);
            q = q.Where(x => owed.Contains(x.Id));
            if (f.Due == "Overdue") q = q.Where(x => x.DueDate != null && x.DueDate < c.Today);
        }
        var rows = from x in q
                   join p in db.Parties.AsNoTracking() on x.VendorPartyId equals p.Id
                   orderby (t != null && x.PurchaseNo == t) descending, x.Date descending
                   select new { x.Id, x.PurchaseNo, x.Kind, x.Status, p.Name, x.Date, x.Total, Exact = t != null && x.PurchaseNo == t };
        return await GroupAsync(returns ? "purchase-returns" : "purchases", returns ? "Purchase returns" : "Purchases", rows, c.Take, r => new SearchHit(r.Id, r.PurchaseNo ?? "Draft", PurchasePaths[r.Kind].Type, r.Name,
            r.Date, r.Total, r.Status.ToString(), $"/app/purchasing/{PurchasePaths[r.Kind].Path}/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> OrdersAsync(Ctx c, PurchaseOrderStatus? status, CancellationToken ct)
    {
        var (t, f) = (c.Text, c.F);
        var q = db.PurchaseOrders.AsNoTracking().Where(o => c.Visible.Contains(o.BranchId));
        if (t is not null) q = q.Where(o => o.OrderNo.Contains(t) || db.Parties.Any(p => p.Id == o.VendorPartyId && (p.Name.Contains(t) || p.Phone!.Contains(t))));
        if (status is { } st) q = q.Where(o => o.Status == st);
        if (f.From is { } from) q = q.Where(o => o.Date >= from);
        if (f.To is { } to) q = q.Where(o => o.Date <= to);
        if (f.Min is { } min) q = q.Where(o => o.Total >= min);
        if (f.Max is { } max) q = q.Where(o => o.Total <= max);
        if (f.Mine) q = q.Where(o => o.CreatedByUserId == c.UserId);
        var rows = from o in q
                   join p in db.Parties.AsNoTracking() on o.VendorPartyId equals p.Id
                   orderby o.OrderNo == t descending, o.Date descending
                   select new { o.Id, o.OrderNo, o.Status, p.Name, o.Date, o.Total, Exact = t != null && o.OrderNo == t };
        return GroupAsync("orders", "Purchase orders", rows, c.Take, r => new SearchHit(r.Id, r.OrderNo, "Order", r.Name, r.Date, r.Total,
            r.Status.ToString(), $"/app/purchasing/orders/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> StockAsync(Ctx c, CancellationToken ct)
    {
        var (t, f) = (c.Text, c.F);
        var q = db.StockDocuments.AsNoTracking().Where(d => c.Visible.Contains(d.BranchId));
        if (t is not null) q = q.Where(d => d.DocNo.Contains(t) || d.Notes!.Contains(t));
        if (f.From is { } from) q = q.Where(d => d.Date >= from);
        if (f.To is { } to) q = q.Where(d => d.Date <= to);
        if (f.Min is { } min) q = q.Where(d => d.Value >= min);
        if (f.Max is { } max) q = q.Where(d => d.Value <= max);
        if (f.Mine) q = q.Where(d => d.CreatedByUserId == c.UserId);
        var rows = q.OrderByDescending(d => d.DocNo == t).ThenByDescending(d => d.Date)
            .Select(d => new { d.Id, d.DocNo, d.Kind, d.Notes, d.Date, d.Value, Exact = t != null && d.DocNo == t });
        // Stock documents are posted when saved.
        return GroupAsync("stock", "Stock documents", rows, c.Take, r => new SearchHit(r.Id, r.DocNo, r.Kind.ToString(), r.Notes, r.Date, r.Value,
            "Posted", $"/app/stock/documents/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> VouchersAsync(Ctx c, JournalStatus? status, CancellationToken ct)
    {
        var (t, f) = (c.Text, c.F);
        var q = db.JournalEntries.AsNoTracking().Where(v => c.Visible.Contains(v.BranchId));
        if (t is not null) q = q.Where(v => v.VoucherNo.Contains(t) || v.Reference!.Contains(t) || v.Narration!.Contains(t));
        if (status is { } st) q = q.Where(v => v.Status == st);
        if (f.From is { } from) q = q.Where(v => v.EntryDate >= from);
        if (f.To is { } to) q = q.Where(v => v.EntryDate <= to);
        if (f.Min is { } min) q = q.Where(v => v.Amount >= min);
        if (f.Max is { } max) q = q.Where(v => v.Amount <= max);
        if (f.Mine) q = q.Where(v => v.CreatedByUserId == c.UserId);
        var rows = q.OrderByDescending(v => v.VoucherNo == t).ThenByDescending(v => v.EntryDate).ThenByDescending(v => v.Number)
            .Select(v => new { v.Id, v.VoucherNo, v.VoucherType, v.Narration, v.EntryDate, v.Amount, v.Status, Exact = t != null && v.VoucherNo == t });
        return GroupAsync("vouchers", "Vouchers", rows, c.Take, r => new SearchHit(r.Id, r.VoucherNo, r.VoucherType, r.Narration, r.EntryDate, r.Amount,
            r.Status.ToString(), $"/app/accounts/transactions/vouchers/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> ChequesAsync(Ctx c, ChequeStatus? status, CancellationToken ct)
    {
        var (t, f) = (c.Text, c.F);
        var q = db.Cheques.AsNoTracking().Where(x => c.Visible.Contains(x.BranchId));
        if (t is not null)
            q = q.Where(x => x.ChequeNo.Contains(t) || x.BankName.Contains(t) || x.Reference!.Contains(t) || db.Parties.Any(p => p.Id == x.PartyId && p.Name.Contains(t)));
        if (status is { } st) q = q.Where(x => x.Status == st);
        if (f.From is { } from) q = q.Where(x => x.ChequeDate >= from);
        if (f.To is { } to) q = q.Where(x => x.ChequeDate <= to);
        if (f.Min is { } min) q = q.Where(x => x.Amount >= min);
        if (f.Max is { } max) q = q.Where(x => x.Amount <= max);
        if (f.Mine) q = q.Where(x => x.CreatedByUserId == c.UserId);
        var rows = from x in q
                   join p in db.Parties.AsNoTracking() on x.PartyId equals p.Id into pj
                   from p in pj.DefaultIfEmpty()
                   orderby x.ChequeNo == t descending, x.ChequeDate descending
                   select new { x.Id, x.ChequeNo, x.BankName, Party = p != null ? p.Name : null, x.ChequeDate, x.Amount, x.Status };
        // A cheque number is the bank's, not ours: it may repeat across banks, so it never opens on its own.
        return GroupAsync("cheques", "Cheques", rows, c.Take, r => new SearchHit(r.Id, r.ChequeNo, r.BankName, r.Party, r.ChequeDate, r.Amount,
            r.Status.ToString(), $"/app/accounts/cash-bank/cheques/{r.Id}", false), ct);
    }

    private Task<SearchGroup> PartiesAsync(Ctx c, CancellationToken ct)
    {
        var t = c.Text;
        var q = db.Parties.AsNoTracking().Where(p => p.BranchId == null || c.Visible.Contains(p.BranchId.Value));
        if (t is not null)
            q = q.Where(p => p.Code.Contains(t) || p.Name.Contains(t) || p.NameUr!.Contains(t) || p.Phone!.Contains(t) || p.WhatsApp!.Contains(t)
                             || p.Cnic!.Contains(t) || p.Ntn!.Contains(t) || p.City!.Contains(t) || p.Email!.Contains(t));
        if (c.F.Mine) q = q.Where(p => p.CreatedByUserId == c.UserId);
        var rows = q.OrderByDescending(p => t != null && p.Name.StartsWith(t)).ThenBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.Type, p.Code, p.Phone, p.City, p.IsActive });
        return GroupAsync("parties", "Parties", rows, c.Take, r => new SearchHit(r.Id, r.Name, r.Type.ToString(),
            string.Join(" · ", new[] { r.Code, r.Phone, r.City }.Where(s => !string.IsNullOrWhiteSpace(s))), null, null,
            r.IsActive ? "Active" : "Inactive", $"/app/accounts/chart/parties/{r.Id}", false), ct);
    }

    private Task<SearchGroup> ProductsAsync(Ctx c, CancellationToken ct)
    {
        var t = c.Text;
        var q = db.Products.AsNoTracking();
        if (t is not null)
            q = q.Where(p => p.Sku.Contains(t) || p.Name.Contains(t) || p.NameUr!.Contains(t)
                             || db.Barcodes.Any(b => b.ProductId == p.Id && b.Code == t) || db.ProductVariants.Any(v => v.ProductId == p.Id && v.Sku.Contains(t)));
        if (c.F.Mine) q = q.Where(p => p.CreatedByUserId == c.UserId);
        var rows = from p in q
                   let exact = t != null && (p.Sku == t || db.Barcodes.Any(b => b.ProductId == p.Id && b.Code == t) || db.ProductVariants.Any(v => v.ProductId == p.Id && v.Sku == t))
                   orderby exact descending, (t != null && p.Name.StartsWith(t)) descending, p.Name
                   select new { p.Id, p.Name, p.Sku, p.Type, p.IsActive, Exact = exact };
        return GroupAsync("products", "Products", rows, c.Take, r => new SearchHit(r.Id, r.Name, r.Type.ToString(), r.Sku, null, null,
            r.IsActive ? "Active" : "Inactive", $"/app/products/items/{r.Id}", r.Exact), ct);
    }
}
