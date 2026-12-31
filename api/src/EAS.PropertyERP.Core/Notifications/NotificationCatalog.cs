using System.Globalization;
using System.Text.Json;
using EAS.PropertyERP.Core.Security;

namespace EAS.PropertyERP.Core.Notifications;

/// <summary>How an audited action reads in the bell: a sentence, who may see it, and where it links.</summary>
public sealed record NotificationText(string Title, string? Body, string? Link, string? Permission, NotificationKind KindForOthers);

/// <summary>
/// Turns audit entries into notifications (who did what to which record). One table, by entity type: the noun, the
/// permission a member needs to be told, and the page that shows it. An entity type not listed, and daily work that is
/// only added, changed or posted, is told to nobody but the user it is about (the audit log keeps it).
/// </summary>
public static class NotificationCatalog
{
    // Daily: day-to-day work (bills, stock, vouchers, items). Others hear only when it is deleted, cancelled or reversed.
    private sealed record Kind(string Noun, string? Permission, Func<Guid, string>? Link, bool Daily = false);

    private static readonly Dictionary<string, Kind> Entities = new()
    {
        ["SaleInvoice"] = new("sale", Permissions.Sales.View, id => $"/app/sales/invoices/{id}", Daily: true),
        ["SalesSettings"] = new("sales rules", Permissions.Sales.View, _ => "/app/sales/settings"),
        ["PricePolicyVersion"] = new("price policy", Permissions.Sales.View, _ => "/app/sales/price-policy"),
        ["Purchase"] = new("purchase", Permissions.Purchases.View, id => $"/app/purchasing/purchases/{id}", Daily: true),
        ["PurchaseOrder"] = new("purchase order", Permissions.Purchases.View, id => $"/app/purchasing/orders/{id}", Daily: true),
        ["StockDocument"] = new("stock document", Permissions.Stock.View, id => $"/app/stock/documents/{id}", Daily: true),
        ["Store"] = new("store", Permissions.Stock.View, _ => "/app/stock/stores"),
        ["Product"] = new("product", Permissions.Products.View, id => $"/app/products/items/{id}", Daily: true),
        ["ProductBom"] = new("bill of materials", Permissions.Products.View, null, Daily: true),
        ["ProductCategory"] = new("category", Permissions.Products.View, _ => "/app/products/catalog"),
        ["ProductFamily"] = new("family", Permissions.Products.View, _ => "/app/products/catalog"),
        ["VariantAttribute"] = new("colours & sizes list", Permissions.Products.View, _ => "/app/products/variants"),
        ["MeasureUnit"] = new("unit of measure", Permissions.Products.View, _ => "/app/products/units"),
        ["MeasureCombination"] = new("measurement combination", Permissions.Products.View, id => $"/app/products/measurements/{id}"),
        ["InventorySettings"] = new("inventory control", Permissions.Products.View, _ => "/app/products/settings"),
        ["FormDesign"] = new("form design", Permissions.Settings.Manage, _ => "/app/products/form-designer"),
        ["Barcode"] = new("barcode", Permissions.Products.View, null, Daily: true),
        ["BarcodeSettings"] = new("barcode settings", Permissions.Products.View, _ => "/app/products/barcodes"),
        ["LabelTemplate"] = new("label template", Permissions.Products.View, id => $"/app/products/barcodes/templates/{id}"),
        ["CompanyProfile"] = new("letterhead", Permissions.Settings.Manage, _ => "/app/settings/print?tab=letterhead"),
        ["PrintDocumentSetting"] = new("print settings", Permissions.Settings.Manage, _ => "/app/settings/print"),
        ["PrintReport"] = new("report", Permissions.Settings.Manage, id => $"/app/settings/print/reports/{id}"),
        ["PrinterProfile"] = new("printer", Permissions.Barcodes.Manage, _ => "/app/products/barcodes?tab=printers"),
        ["LabelPrintLog"] = new("labels", Permissions.Barcodes.Print, _ => "/app/products/print-labels", Daily: true),
        ["Party"] = new("party", Permissions.Parties.View, id => $"/app/accounts/chart/parties/{id}", Daily: true),
        ["AccountNode"] = new("account", Permissions.Accounts.View, _ => "/app/accounts/chart"),
        ["AccountMapping"] = new("account mapping", Permissions.Accounts.View, null),
        ["JournalEntry"] = new("voucher", Permissions.Vouchers.View, id => $"/app/accounts/transactions/vouchers/{id}", Daily: true),
        ["Cheque"] = new("cheque", Permissions.Vouchers.View, null, Daily: true),
        ["FiscalYear"] = new("fiscal year", Permissions.Accounts.View, null),
        ["DocumentSeries"] = new("numbering series", Permissions.Settings.Manage, _ => "/app/settings/numbering"),
        ["User"] = new("user", Permissions.Users.View, id => $"/app/settings/users/{id}"),
        ["Role"] = new("role", Permissions.Roles.View, id => $"/app/settings/roles/{id}"),
        ["Branch"] = new("branch", Permissions.Branches.View, id => $"/app/settings/branches/{id}"),
        ["MenuLayout"] = new("sidebar", Permissions.Menu.Design, _ => "/app/settings/sidebar"),
        ["MenuTemplate"] = new("sidebar template", Permissions.Menu.Design, _ => "/app/settings/sidebar"),
    };

    /// <summary>The last word of an action, as a verb in the past.</summary>
    private static readonly Dictionary<string, string> Verbs = new()
    {
        ["created"] = "added", ["updated"] = "changed", ["changed"] = "changed", ["deleted"] = "deleted", ["removed"] = "removed",
        ["posted"] = "posted", ["cancelled"] = "cancelled", ["saved"] = "saved", ["reversed"] = "reversed", ["received"] = "received",
        ["issued"] = "issued", ["imported"] = "imported", ["combined"] = "combined", ["activated"] = "activated", ["closed"] = "closed",
        ["reopened"] = "reopened", ["locked"] = "locked", ["unlocked"] = "unlocked", ["invited"] = "invited", ["resent"] = "re-sent the invite of",
        ["deactivated"] = "deactivated", ["reactivated"] = "reactivated", ["applied"] = "applied", ["published"] = "published",
        ["moved"] = "moved", ["reordered"] = "reordered", ["generated"] = "made codes for", ["added"] = "added", ["migrated"] = "rebuilt",
        ["recoded"] = "renumbered", ["enabled"] = "turned on", ["disabled"] = "turned off", ["set_by_admin"] = "set the password of",
    };

    private static readonly HashSet<string> Warnings = ["deleted", "removed", "cancelled", "reversed", "deactivated", "locked", "disabled"];

    /// <summary>Sign-in and session events, and platform events, are not notifications.</summary>
    public static bool IsSkipped(string action) =>
        action.StartsWith("auth.", StringComparison.Ordinal) || action.StartsWith("platform.", StringComparison.Ordinal)
        || action.StartsWith("organization.", StringComparison.Ordinal);

    public static NotificationText Describe(string action, string? entityType, Guid? entityId, string? changesJson, string actor)
    {
        var last = action.Split('.')[^1];
        var verb = Verbs.GetValueOrDefault(last) ?? last.Replace('_', ' ');
        Entities.TryGetValue(entityType ?? "", out var kind);
        var noun = kind?.Noun ?? Humanize(entityType) ?? Humanize(action.Split('.')[0]) ?? "record";
        // "product.variants.saved" → "saved the colours & sizes of product TAP"
        var middle = action.Split('.') is { Length: 3 } parts && parts[1] is "variants" ? "the colours & sizes of " : "";
        var (detail, total) = Details(changesJson);
        var title = $"{actor} {verb} {middle}{noun}{(detail is null ? "" : " " + detail)}";
        if (title.Length > Notification.TitleMax) title = title[..(Notification.TitleMax - 1)] + "…";
        var body = total is null ? null : $"Total {total.Value.ToString("#,0.##", CultureInfo.InvariantCulture)}";
        // A deleted record has no page to open.
        var link = kind?.Link is { } make && entityId is { } id && last is not ("deleted" or "removed") ? make(id) : null;
        var warns = Warnings.Contains(last);
        var permission = kind is { Daily: true } && !warns ? null : kind?.Permission;
        return new NotificationText(title, body, link, permission, warns ? NotificationKind.Warning : NotificationKind.Info);
    }

    private static string? Humanize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var chars = new List<char>();
        foreach (var c in name.Replace('_', ' ').Replace('-', ' '))
        {
            if (char.IsUpper(c) && chars.Count > 0 && chars[^1] != ' ') chars.Add(' ');
            chars.Add(char.ToLowerInvariant(c));
        }
        return new string(chars.ToArray());
    }

    private static readonly string[] NumberKeys = ["InvoiceNo", "PurchaseNo", "OrderNo", "DocNo", "VoucherNo", "ChequeNo", "Sku", "Code"];
    private static readonly string[] NameKeys = ["Name", "FullName", "Email", "Title"];

    /// <summary>"INV-2627-00004", "TAP · Mixer tap"; and a money total when the record has one.</summary>
    private static (string? Detail, decimal? Total) Details(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, null);
            // Updates are stored as { before, after }: describe the record as it is now.
            if (root.TryGetProperty("after", out var after) && after.ValueKind == JsonValueKind.Object) root = after;
            else if (root.TryGetProperty("After", out var after2) && after2.ValueKind == JsonValueKind.Object) root = after2;
            string? Find(string[] keys) => keys.Select(k => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null)
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            var number = Find(NumberKeys);
            var name = Find(NameKeys);
            var detail = number is not null && name is not null && name != number ? $"{number} · {name}" : number ?? name;
            decimal? total = root.TryGetProperty("Total", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDecimal() : null;
            return (detail, total);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }
}
