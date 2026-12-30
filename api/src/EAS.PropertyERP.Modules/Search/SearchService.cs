using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Search;

/// <summary>One record found: its number or name, what kind it is, who it is for, and the page that opens it.</summary>
public sealed record SearchHit(Guid Id, string Title, string? Type, string? Subtitle, DateOnly? Date, decimal? Amount, string? Status, string Link, bool Exact);

/// <summary>The records of one kind that match, newest first (exact numbers first), and how many there are in all.</summary>
public sealed record SearchGroup(string Kind, string Label, int Count, IReadOnlyList<SearchHit> Hits);

/// <summary>Exact: the page to open straight away when the text is one record's full number (a scanned bill), else null.</summary>
public sealed record SearchResult(string Term, string? Exact, IReadOnlyList<SearchGroup> Groups);

/// <summary>
/// The top bar's record search: documents by number (and party, reference, bilty, vehicle), parties by name or phone,
/// products by SKU, name or barcode. Each kind only when its module is on and the user may view it, in their branches.
/// </summary>
public sealed class SearchService(AppDbContext db, ITenantContext tenant, IBranchScope branches, IPermissionService permissions, ITenantModules modules)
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

    public async Task<SearchResult> SearchAsync(string? q, string? kind, int take, CancellationToken ct = default)
    {
        var t = Term(q);
        if (t.Length < MinLength) return new SearchResult(t, null, []);
        take = Math.Clamp(take, 1, MaxTake);
        var tenantId = tenant.TenantId ?? throw new TenantContextMissingException();
        var userId = tenant.UserId ?? throw new TenantContextMissingException();
        var granted = await permissions.GetAsync(tenantId, userId, ct);
        var enabled = await modules.EnabledAsync(tenantId, ct);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        bool May(string module, string permission, string key) => (kind is null || kind == key) && enabled.Contains(module) && granted.Contains(permission);

        var groups = new List<SearchGroup>();
        // One after another: a DbContext runs one query at a time.
        if (May(ErpModules.Sales, Permissions.Sales.View, "sales")) groups.Add(await SalesAsync(t, visible, take, ct));
        if (May(ErpModules.Purchasing, Permissions.Purchases.View, "purchases")) groups.Add(await PurchasesAsync(t, visible, take, ct));
        if (May(ErpModules.Purchasing, Permissions.Purchases.View, "orders")) groups.Add(await OrdersAsync(t, visible, take, ct));
        if (May(ErpModules.Stock, Permissions.Stock.View, "stock")) groups.Add(await StockAsync(t, visible, take, ct));
        if (May(ErpModules.Accounts, Permissions.Vouchers.View, "vouchers")) groups.Add(await VouchersAsync(t, visible, take, ct));
        if (May(ErpModules.Accounts, Permissions.Vouchers.View, "cheques")) groups.Add(await ChequesAsync(t, visible, take, ct));
        if (May(ErpModules.Accounts, Permissions.Parties.View, "parties")) groups.Add(await PartiesAsync(t, visible, take, ct));
        if (May(ErpModules.Products, Permissions.Products.View, "products")) groups.Add(await ProductsAsync(t, take, ct));

        var found = groups.Where(g => g.Count > 0).ToList();
        var exact = found.SelectMany(g => g.Hits).Where(h => h.Exact).Take(2).ToList();
        return new SearchResult(t, exact.Count == 1 ? exact[0].Link : null, found);
    }

    private static async Task<SearchGroup> GroupAsync<T>(string kind, string label, IQueryable<T> matches, int take, Func<T, SearchHit> hit, CancellationToken ct)
    {
        var count = await matches.CountAsync(ct);
        var rows = count == 0 ? [] : await matches.Take(take).ToListAsync(ct);
        return new SearchGroup(kind, label, count, rows.Select(hit).ToList());
    }

    private sealed record DocRow(Guid Id, string? Number, string? Type, string? Party, DateOnly Date, decimal Amount, string? Status, bool Exact);

    private Task<SearchGroup> SalesAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from s in db.SaleInvoices.AsNoTracking()
                join p in db.Parties.AsNoTracking() on s.CustomerPartyId equals p.Id into pj
                from p in pj.DefaultIfEmpty()
                where visible.Contains(s.BranchId)
                      && (s.InvoiceNo!.Contains(t) || s.WalkInName!.Contains(t) || s.WalkInPhone!.Contains(t) || s.CustomerRef!.Contains(t)
                          || s.BiltyNo!.Contains(t) || s.VehicleNo!.Contains(t) || p.Name.Contains(t) || p.Phone!.Contains(t))
                orderby s.InvoiceNo == t descending, s.Date descending, s.CreatedAt descending
                select new { s.Id, s.InvoiceNo, s.Kind, s.Status, Party = p != null ? p.Name : s.WalkInName, s.Date, s.Total, Exact = s.InvoiceNo == t };
        return GroupAsync("sales", "Sales", q, take, r => new SearchHit(r.Id, r.InvoiceNo ?? "Draft", r.Kind == SaleKind.Return ? "Return" : "Invoice",
            r.Party ?? "Walk-in", r.Date, r.Total, r.Status.ToString(), $"/app/sales/{(r.Kind == SaleKind.Return ? "returns" : "invoices")}/{r.Id}", r.Exact), ct);
    }

    private static readonly Dictionary<PurchaseKind, (string Path, string Type)> PurchasePaths = new()
    {
        [PurchaseKind.Direct] = ("purchases", "Purchase"), [PurchaseKind.Grn] = ("grns", "GRN"),
        [PurchaseKind.Bill] = ("bills", "Bill"), [PurchaseKind.Return] = ("returns", "Return"),
    };

    private Task<SearchGroup> PurchasesAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from x in db.Purchases.AsNoTracking()
                join p in db.Parties.AsNoTracking() on x.VendorPartyId equals p.Id
                where visible.Contains(x.BranchId)
                      && (x.PurchaseNo!.Contains(t) || x.VendorBillNo!.Contains(t) || x.BiltyNo!.Contains(t) || x.VehicleNo!.Contains(t)
                          || x.GatePassNo!.Contains(t) || p.Name.Contains(t) || p.Phone!.Contains(t))
                orderby x.PurchaseNo == t descending, x.Date descending
                select new { x.Id, x.PurchaseNo, x.Kind, x.Status, p.Name, x.Date, x.Total, Exact = x.PurchaseNo == t };
        return GroupAsync("purchases", "Purchases", q, take, r => new SearchHit(r.Id, r.PurchaseNo ?? "Draft", PurchasePaths[r.Kind].Type, r.Name,
            r.Date, r.Total, r.Status.ToString(), $"/app/purchasing/{PurchasePaths[r.Kind].Path}/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> OrdersAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from o in db.PurchaseOrders.AsNoTracking()
                join p in db.Parties.AsNoTracking() on o.VendorPartyId equals p.Id
                where visible.Contains(o.BranchId) && (o.OrderNo.Contains(t) || p.Name.Contains(t) || p.Phone!.Contains(t))
                orderby o.OrderNo == t descending, o.Date descending
                select new { o.Id, o.OrderNo, o.Status, p.Name, o.Date, o.Total, Exact = o.OrderNo == t };
        return GroupAsync("orders", "Purchase orders", q, take, r => new SearchHit(r.Id, r.OrderNo, "Order", r.Name, r.Date, r.Total,
            r.Status.ToString(), $"/app/purchasing/orders/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> StockAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from d in db.StockDocuments.AsNoTracking()
                where visible.Contains(d.BranchId) && (d.DocNo.Contains(t) || d.Notes!.Contains(t))
                orderby d.DocNo == t descending, d.Date descending
                select new { d.Id, d.DocNo, d.Kind, d.Notes, d.Date, d.Value, Exact = d.DocNo == t };
        return GroupAsync("stock", "Stock documents", q, take, r => new SearchHit(r.Id, r.DocNo, r.Kind.ToString(), r.Notes, r.Date, r.Value,
            null, $"/app/stock/documents/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> VouchersAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from v in db.JournalEntries.AsNoTracking()
                where visible.Contains(v.BranchId) && (v.VoucherNo.Contains(t) || v.Reference!.Contains(t) || v.Narration!.Contains(t))
                orderby v.VoucherNo == t descending, v.EntryDate descending, v.Number descending
                select new { v.Id, v.VoucherNo, v.VoucherType, v.Narration, v.EntryDate, v.Amount, v.Status, Exact = v.VoucherNo == t };
        return GroupAsync("vouchers", "Vouchers", q, take, r => new SearchHit(r.Id, r.VoucherNo, r.VoucherType, r.Narration, r.EntryDate, r.Amount,
            r.Status.ToString(), $"/app/accounts/transactions/vouchers/{r.Id}", r.Exact), ct);
    }

    private Task<SearchGroup> ChequesAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from c in db.Cheques.AsNoTracking()
                join p in db.Parties.AsNoTracking() on c.PartyId equals p.Id into pj
                from p in pj.DefaultIfEmpty()
                where visible.Contains(c.BranchId) && (c.ChequeNo.Contains(t) || c.BankName.Contains(t) || c.Reference!.Contains(t) || p.Name.Contains(t))
                orderby c.ChequeNo == t descending, c.ChequeDate descending
                select new { c.Id, c.ChequeNo, c.BankName, Party = p != null ? p.Name : null, c.ChequeDate, c.Amount, c.Status };
        // A cheque number is the bank's, not ours: it may repeat across banks, so it never opens on its own.
        return GroupAsync("cheques", "Cheques", q, take, r => new SearchHit(r.Id, r.ChequeNo, r.BankName, r.Party, r.ChequeDate, r.Amount,
            r.Status.ToString(), $"/app/accounts/cash-bank/cheques/{r.Id}", false), ct);
    }

    private Task<SearchGroup> PartiesAsync(string t, IReadOnlyList<Guid> visible, int take, CancellationToken ct)
    {
        var q = from p in db.Parties.AsNoTracking()
                where (p.BranchId == null || visible.Contains(p.BranchId.Value))
                      && (p.Code.Contains(t) || p.Name.Contains(t) || p.NameUr!.Contains(t) || p.Phone!.Contains(t) || p.WhatsApp!.Contains(t)
                          || p.Cnic!.Contains(t) || p.Ntn!.Contains(t) || p.City!.Contains(t) || p.Email!.Contains(t))
                orderby p.Name.StartsWith(t) descending, p.Name
                select new { p.Id, p.Name, p.Type, p.Code, p.Phone, p.City, p.IsActive };
        return GroupAsync("parties", "Parties", q, take, r => new SearchHit(r.Id, r.Name, r.Type.ToString(),
            string.Join(" · ", new[] { r.Code, r.Phone, r.City }.Where(s => !string.IsNullOrWhiteSpace(s))), null, null,
            r.IsActive ? null : "Inactive", $"/app/accounts/chart/parties/{r.Id}", false), ct);
    }

    private Task<SearchGroup> ProductsAsync(string t, int take, CancellationToken ct)
    {
        var q = from p in db.Products.AsNoTracking()
                let code = db.Barcodes.Any(b => b.ProductId == p.Id && b.Code == t) || db.ProductVariants.Any(v => v.ProductId == p.Id && v.Sku == t)
                where p.Sku.Contains(t) || p.Name.Contains(t) || p.NameUr!.Contains(t) || code
                      || db.ProductVariants.Any(v => v.ProductId == p.Id && v.Sku.Contains(t))
                orderby (p.Sku == t || code) descending, p.Name.StartsWith(t) descending, p.Name
                select new { p.Id, p.Name, p.Sku, p.Type, p.IsActive, Exact = p.Sku == t || code };
        return GroupAsync("products", "Products", q, take, r => new SearchHit(r.Id, r.Name, r.Type.ToString(), r.Sku, null, null,
            r.IsActive ? null : "Inactive", $"/app/products/items/{r.Id}", r.Exact), ct);
    }
}
