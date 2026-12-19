using System.Globalization;
using System.Text.RegularExpressions;

namespace EAS.PropertyERP.Modules.Printing.Canvas;

/// <summary>
/// What a template is drawn with, kept apart from the template: named values (<c>doc.number</c>, <c>company.name</c>…) and
/// lists a table repeats (<c>items</c>, <c>lines</c>). Numbers are stored plain ("37700.00") and formatted where they print.
/// Today it is sample data; later each ERP module fills one from its own document (template + data = the document).
/// </summary>
public sealed class CanvasData
{
    public Dictionary<string, string?> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Dictionary<string, string?>>> Lists { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? LogoDataUrl { get; set; }

    public CanvasData Set(string key, string? value)
    {
        Fields[key] = value;
        return this;
    }

    public CanvasData Set(string key, decimal value) => Set(key, value.ToString("0.00", CultureInfo.InvariantCulture));
}

/// <summary>Sample data for trying a design: normal, long texts, many rows, big amounts, optional fields empty.</summary>
public enum SampleVariant { Normal = 1, LongText = 2, ManyRows = 3, BigAmounts = 4, Empty = 5 }

/// <summary>One placeholder the designer offers: <c>{{key}}</c>, its label and the list it belongs to (null = the document).</summary>
public sealed record CanvasField(string Key, string Label, string? List = null);

/// <summary>Filling placeholders: <c>{{doc.total|money}}</c>; a row's own values come first, then the document's.</summary>
public static partial class CanvasText
{
    public static string Fill(string? text, CanvasData data, IReadOnlyDictionary<string, string?>? row = null) =>
        string.IsNullOrEmpty(text) ? "" : Placeholder().Replace(text, m =>
        {
            var key = m.Groups[1].Value;
            string? value = null;
            if (row is not null && row.TryGetValue(key, out var r)) value = r;
            else if (data.Fields.TryGetValue(key, out var f)) value = f;
            return Format(value, m.Groups[2].Success ? m.Groups[2].Value : null);
        });

    public static bool HasPlaceholder(string? text) => text is not null && Placeholder().IsMatch(text);

    public static string Format(string? value, string? filter)
    {
        if (value is null) return "";
        var number = decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n);
        return filter switch
        {
            "money" when number => PrintFormat.Money(n),
            "number" when number => n.ToString("#,##0.##", CultureInfo.InvariantCulture),
            "qty" when number => PrintFormat.Qty(n),
            "upper" => value.ToUpperInvariant(),
            "words" when number => PrintFormat.RupeesInWords(n),
            _ => value,
        };
    }

    public static string Format(string value, ValueFormat format) => format switch
    {
        ValueFormat.Money => Format(value, "money"),
        ValueFormat.Number => Format(value, "number"),
        ValueFormat.Qty => Format(value, "qty"),
        _ => value,
    };

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_.]+)\s*(?:\|\s*([a-z]+)\s*)?\}\}")]
    private static partial Regex Placeholder();
}

/// <summary>The sample documents and the placeholders each kind of document offers.</summary>
public static class CanvasSamples
{
    private static readonly string[] CompanyFields =
        ["company.name", "company.nameUr", "company.tagline", "company.address", "company.phone", "company.email", "company.website", "company.ntn", "company.strn", "company.bank"];

    public static IReadOnlyList<CanvasField> Fields(CanvasDocType doc)
    {
        var list = new List<CanvasField>
        {
            new("company.name", "Company name"), new("company.nameUr", "Company name (Urdu)"), new("company.tagline", "Tagline"),
            new("company.address", "Company address"), new("company.phone", "Company phone"), new("company.email", "Company email"),
            new("company.website", "Website"), new("company.ntn", "NTN"), new("company.strn", "STRN"), new("company.bank", "Bank details"),
            new("branch.name", "Branch name"), new("branch.address", "Branch address"), new("printed", "Printed on"),
        };
        if (doc == CanvasDocType.SaleInvoice)
            list.AddRange([
                new("doc.title", "Document title"), new("doc.number", "Invoice number"), new("doc.date", "Invoice date"), new("doc.dueDate", "Due date"),
                new("doc.payment", "Cash / credit"), new("doc.store", "Store"), new("doc.reference", "Customer reference"), new("doc.bilty", "Bilty number"),
                new("doc.vehicle", "Vehicle"), new("customer.name", "Customer name"), new("customer.nameUr", "Customer name (Urdu)"),
                new("customer.address", "Customer address"), new("customer.phone", "Customer phone"), new("doc.subtotal", "Subtotal"),
                new("doc.discount", "Discount"), new("doc.freight", "Freight"), new("doc.total", "Grand total"), new("doc.totalWords", "Total in words"),
                new("doc.received", "Received"), new("doc.balance", "Balance"), new("doc.previousBalance", "Previous balance"), new("doc.totalDue", "Total due"),
                new("doc.notes", "Notes"), new("doc.terms", "Terms"), new("doc.footer", "Footer"),
                new("no", "Row number", "items"), new("sku", "Item code", "items"), new("name", "Item name", "items"), new("nameUr", "Item name (Urdu)", "items"),
                new("variant", "Variant", "items"), new("qty", "Quantity", "items"), new("unit", "Unit", "items"), new("rate", "Rate", "items"),
                new("discount", "Discount", "items"), new("amount", "Amount", "items"),
            ]);
        else if (doc == CanvasDocType.Voucher)
            list.AddRange([
                new("doc.title", "Voucher title"), new("doc.number", "Voucher number"), new("doc.date", "Voucher date"), new("doc.type", "Voucher type"),
                new("doc.reference", "Reference"), new("doc.party", "Party / account"), new("doc.narration", "Narration"), new("doc.total", "Total"),
                new("doc.totalWords", "Total in words"), new("doc.enteredBy", "Entered by"), new("doc.footer", "Footer"),
                new("no", "Row number", "lines"), new("code", "Account code", "lines"), new("account", "Account", "lines"),
                new("narration", "Line narration", "lines"), new("debit", "Debit", "lines"), new("credit", "Credit", "lines"),
            ]);
        return list;
    }

    /// <summary>The lists each kind of document has, for a table to repeat.</summary>
    public static IReadOnlyList<string> Lists(CanvasDocType doc) => doc switch
    {
        CanvasDocType.SaleInvoice => ["items"],
        CanvasDocType.Voucher => ["lines"],
        _ => [],
    };

    private static readonly (string Name, string Ur, string Sku, string Unit, decimal Rate)[] Products =
    [
        ("Brass door handle", "پیتل دروازے کا ہینڈل", "BR-HNG-01", "pcs", 850), ("Brass cabinet knob", "پیتل کیبنٹ ناب", "BR-KNB-02", "pcs", 120),
        ("Brass hinge", "پیتل قبضہ", "BR-HNG-03", "pair", 450), ("Brass tower bolt", "پیتل ٹاور بولٹ", "BR-TWB-04", "pcs", 380),
        ("Brass mortise lock", "پیتل مارٹیس لاک", "BR-LCK-05", "set", 2_650), ("Brass pull handle", "پیتل پل ہینڈل", "BR-PUL-06", "pcs", 1_150),
        ("Brass door stopper", "پیتل ڈور اسٹاپر", "BR-STP-07", "pcs", 290), ("Brass curtain bracket", "پیتل پردے کا بریکٹ", "BR-CRT-08", "pair", 340),
        ("Brass coat hook", "پیتل کوٹ ہک", "BR-HOK-09", "pcs", 210), ("Brass towel ring", "پیتل تولیہ رنگ", "BR-TWL-10", "pcs", 760),
    ];

    /// <summary>
    /// A sample document of a kind: the company's own letterhead (its real name, logo and contact lines, so the design can be
    /// judged on them) with made-up document values. <paramref name="seed"/> picks other rows and numbers.
    /// </summary>
    public static CanvasData Build(CanvasDocType doc, SampleVariant variant, int seed, PrintLetterhead company, DateOnly today)
    {
        var data = new CanvasData { LogoDataUrl = company.LogoDataUrl };
        var empty = variant == SampleVariant.Empty;
        var longText = variant == SampleVariant.LongText;
        data.Set("company.name", longText ? company.Name + " Manufacturers, Importers and General Order Suppliers" : company.Name)
            .Set("company.nameUr", company.NameUr ?? "ای اے ایس براس ورکس").Set("company.tagline", company.Tagline)
            .Set("company.address", company.Address).Set("company.phone", company.Phone).Set("company.email", company.Email)
            .Set("company.website", company.Website).Set("company.ntn", company.Ntn).Set("company.strn", company.Strn)
            .Set("company.bank", company.BankDetails).Set("branch.name", "Head office").Set("branch.address", company.Address)
            .Set("printed", PrintFormat.Date(today) + " 10:30");
        if (empty) foreach (var key in CompanyFields.Skip(2)) data.Fields[key] = null;

        var random = new Random(seed);
        var big = variant == SampleVariant.BigAmounts ? 1_000m : 1m;
        if (doc == CanvasDocType.SaleInvoice)
        {
            var count = variant switch { SampleVariant.ManyRows => 32, SampleVariant.Empty => 1, _ => 3 + random.Next(0, 3) };
            var start = random.Next(Products.Length);
            var rows = new List<Dictionary<string, string?>>();
            decimal subtotal = 0, discounts = 0;
            for (var i = 0; i < count; i++)
            {
                var p = Products[(start + i) % Products.Length];
                var qty = (decimal)(random.Next(1, 25) * (p.Unit == "set" ? 1 : 4));
                var rate = p.Rate * big;
                var discount = i % 3 == 1 ? Math.Round(qty * rate * 0.05m, 0) : 0;
                var amount = qty * rate - discount;
                subtotal += qty * rate;
                discounts += discount;
                rows.Add(Row(("no", (i + 1).ToString(CultureInfo.InvariantCulture)), ("sku", p.Sku),
                    ("name", longText ? p.Name + " with antique gold finish, 8 inch, heavy duty" : p.Name),
                    ("nameUr", longText ? p.Ur + " اینٹیک گولڈ فنش، آٹھ انچ، مضبوط" : p.Ur), ("variant", i % 2 == 0 ? "Antique" : "Gold"),
                    ("qty", N(qty)), ("unit", p.Unit), ("rate", N(rate)), ("discount", discount == 0 ? null : N(discount)), ("amount", N(amount))));
            }
            data.Lists["items"] = rows;
            var freight = empty ? 0 : 500m * big;
            var total = subtotal - discounts + freight;
            var received = empty ? 0 : Math.Round(total * 0.3m / 100, 0) * 100;
            var previous = empty ? 0 : 15_250m * big;
            data.Set("doc.title", "Sales invoice").Set("doc.number", $"SI-{1001 + seed % 900:0000}").Set("doc.date", PrintFormat.Date(today))
                .Set("doc.dueDate", empty ? null : PrintFormat.Date(today.AddDays(30))).Set("doc.payment", "Credit").Set("doc.store", "Main store")
                .Set("doc.reference", empty ? null : "PO-778").Set("doc.bilty", empty ? null : "B-4521").Set("doc.vehicle", empty ? null : "LEA-1234")
                .Set("customer.name", longText ? "Al-Madina Hardware and Sanitary Store Wholesale Dealers (Pvt) Ltd" : "Al-Madina Hardware")
                .Set("customer.nameUr", longText ? "المدینہ ہارڈویئر اینڈ سینیٹری اسٹور ہول سیل ڈیلرز پرائیویٹ لمیٹڈ" : "المدینہ ہارڈویئر")
                .Set("customer.address", empty ? null : longText ? "Shop 12-14, Ground floor, Hafeez Centre, Main Boulevard Gulberg III, Lahore" : "Shop 12, Main Bazar, Lahore")
                .Set("customer.phone", empty ? null : "0300-1234567")
                .Set("doc.subtotal", subtotal).Set("doc.discount", discounts).Set("doc.freight", freight).Set("doc.total", total)
                .Set("doc.totalWords", PrintFormat.RupeesInWords(total)).Set("doc.received", received).Set("doc.balance", total - received)
                .Set("doc.previousBalance", previous).Set("doc.totalDue", previous + total - received)
                .Set("doc.notes", empty ? null : longText ? "Deliver to the back gate after 4 pm. Call the store manager before arriving; the loading area is closed on Fridays." : "Deliver to the back gate.")
                .Set("doc.terms", empty ? null : "Goods once sold will not be taken back. Payment within 30 days.")
                .Set("doc.footer", empty ? null : "Thank you for your business");
        }
        else if (doc == CanvasDocType.Voucher)
        {
            var count = variant switch { SampleVariant.ManyRows => 30, SampleVariant.Empty => 2, _ => 2 + random.Next(0, 3) };
            string[] accounts = ["Brass sheet purchases", "Freight inward", "Labour charges", "Electricity", "Polish and chemicals", "Packing material"];
            var rows = new List<Dictionary<string, string?>>();
            decimal total = 0;
            for (var i = 0; i < count; i++)
            {
                var amount = (random.Next(2, 60) * 500m) * big;
                total += amount;
                var account = accounts[(seed + i) % accounts.Length];
                rows.Add(Row(("no", (i + 1).ToString(CultureInfo.InvariantCulture)), ("code", $"5{(seed + i) % accounts.Length + 1:00}0{i % 9 + 1}"),
                    ("account", longText ? account + " (factory unit 2, Kot Lakhpat industrial estate)" : account),
                    ("narration", empty ? null : longText ? "Paid against bill no. 5521 for the month, including carriage and loading" : "Bill 5521"),
                    ("debit", N(amount)), ("credit", null)));
            }
            rows.Add(Row(("no", (count + 1).ToString(CultureInfo.InvariantCulture)), ("code", "10101"), ("account", "Cash in hand"),
                ("narration", null), ("debit", null), ("credit", N(total))));
            data.Lists["lines"] = rows;
            data.Set("doc.title", "Cash payment voucher").Set("doc.number", $"CPV-{1001 + seed % 900:0000}").Set("doc.date", PrintFormat.Date(today))
                .Set("doc.type", "Cash payment").Set("doc.reference", empty ? null : "INV-5521")
                .Set("doc.party", longText ? "Pak Brass Sheet Traders and Metal Merchants, Brandreth Road" : "Pak Brass Sheet Traders")
                .Set("doc.narration", empty ? null : longText ? "Paid for brass sheet purchase, freight and labour for the month; cheque to follow for the balance." : "Paid for brass sheet purchase")
                .Set("doc.total", total).Set("doc.totalWords", PrintFormat.RupeesInWords(total)).Set("doc.enteredBy", "Accounts")
                .Set("doc.footer", empty ? null : "Computer generated voucher");
        }
        return data;
    }

    private static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    private static Dictionary<string, string?> Row(params (string Key, string? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
}
