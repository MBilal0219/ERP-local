using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Modules.Accounts.Reports;
using EAS.PropertyERP.Modules.Accounts.Vouchers;
using EAS.PropertyERP.Modules.Sales;

namespace EAS.PropertyERP.Modules.Printing.Reports;

/// <summary>One value a report can show: <c>doc.total</c>, or a list's <c>items.qty</c>.</summary>
public sealed record ReportField(string Key, string Label, FieldType Type);

/// <summary>A list of the data a section repeats (invoice items, ledger entries) and the fields of its rows.</summary>
public sealed record ReportList(string Key, string Label, IReadOnlyList<ReportField> Fields);

/// <summary>
/// The data a report is built on (a module's document or report): its fields and lists, the ERP module it belongs to, and
/// whether it prints one record (an invoice) or a period (a ledger).
/// </summary>
public sealed record ReportSource(string Key, string Label, string Module, string ModuleLabel, IReadOnlyList<ReportField> Fields, IReadOnlyList<ReportList> Lists)
{
    public ReportField? Find(string key)
    {
        var f = Fields.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (f is not null) return f;
        var dot = key.IndexOf('.');
        if (dot <= 0) return null;
        var list = Lists.FirstOrDefault(l => l.Key.Equals(key[..dot], StringComparison.OrdinalIgnoreCase));
        return list?.Fields.FirstOrDefault(x => x.Key.Equals(key[(dot + 1)..], StringComparison.OrdinalIgnoreCase)) is { } lf
            ? lf with { Key = $"{list.Key}.{lf.Key}" }
            : null;
    }

    public ReportList? List(string key) => Lists.FirstOrDefault(l => l.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Sample data for trying a design: a normal document, or one long enough to run onto more pages.</summary>
public enum SampleSize { Normal = 1, ManyRows = 2 }

/// <summary>The data sources reports are built on, their sample data, and the real documents turned into report data.</summary>
public static class ReportSources
{
    public const string SaleInvoice = "sale-invoice";
    public const string Voucher = "voucher";
    public const string PartyLedger = "party-ledger";

    private static ReportField F(string key, string label, FieldType type = FieldType.Text) => new(key, label, type);

    /// <summary>The company's letterhead values every report can show.</summary>
    public static readonly IReadOnlyList<ReportField> Company =
    [
        F("company.name", "Company name"), F("company.nameUr", "Company name (Urdu)"), F("company.tagline", "Tagline"),
        F("company.address", "Address"), F("company.phone", "Phone"), F("company.email", "Email"), F("company.website", "Website"),
        F("company.ntn", "NTN"), F("company.strn", "STRN"), F("company.bank", "Bank details"), F("branch.name", "Branch"),
        F("branch.address", "Branch address"), F("printed", "Printed on", FieldType.Date), F("printedBy", "Printed by"),
    ];

    public static readonly IReadOnlyList<ReportSource> All =
    [
        new(SaleInvoice, "Sale invoice", ErpModules.Sales, "Sales",
            [
                F("doc.title", "Title"), F("doc.number", "Invoice no."), F("doc.date", "Invoice date", FieldType.Date),
                F("doc.dueDate", "Due date", FieldType.Date), F("doc.payment", "Cash / credit"), F("doc.status", "Status (Draft, Cancelled)"),
                F("doc.store", "Store"), F("doc.reference", "Customer reference"), F("doc.bilty", "Bilty no."), F("doc.vehicle", "Vehicle no."),
                F("customer.name", "Customer name"), F("customer.nameUr", "Customer name (Urdu)"), F("customer.address", "Customer address"),
                F("customer.phone", "Customer phone"), F("doc.subtotal", "Subtotal", FieldType.Money), F("doc.discount", "Discount", FieldType.Money),
                F("doc.freight", "Freight", FieldType.Money), F("doc.total", "Grand total", FieldType.Money), F("doc.received", "Received", FieldType.Money),
                F("doc.balance", "Balance", FieldType.Money), F("doc.previousBalance", "Previous balance", FieldType.Money),
                F("doc.totalDue", "Total due", FieldType.Money), F("doc.qty", "Total quantity", FieldType.Qty), F("doc.notes", "Notes"),
                F("doc.tax", "Sales tax", FieldType.Money), F("customer.ntn", "Customer NTN"), F("customer.strn", "Customer STRN"),
            ],
            [
                new("items", "Items",
                [
                    F("no", "Sr. no.", FieldType.Number), F("sku", "Item code"), F("name", "Item name"), F("nameUr", "Item name (Urdu)"),
                    F("variant", "Variant"), F("qty", "Quantity", FieldType.Qty), F("unit", "Unit"), F("rate", "Rate", FieldType.Money),
                    F("discount", "Discount", FieldType.Money), F("amount", "Amount", FieldType.Money),
                    F("taxPercent", "Tax %", FieldType.Number), F("tax", "Tax", FieldType.Money),
                ]),
            ]),
        new(Voucher, "Voucher", ErpModules.Accounts, "Accounts",
            [
                F("doc.title", "Title"), F("doc.number", "Voucher no."), F("doc.date", "Voucher date", FieldType.Date), F("doc.type", "Voucher type"),
                F("doc.status", "Status (Reversed…)"), F("doc.reference", "Reference"), F("doc.narration", "Narration"),
                F("doc.total", "Total", FieldType.Money), F("doc.enteredBy", "Entered by"),
            ],
            [
                new("lines", "Lines",
                [
                    F("no", "Sr. no.", FieldType.Number), F("code", "Account code"), F("account", "Account"), F("narration", "Narration"),
                    F("debit", "Debit", FieldType.Money), F("credit", "Credit", FieldType.Money), F("balance", "Account balance", FieldType.Money),
                ]),
            ]),
        new(PartyLedger, "Party ledger", ErpModules.Accounts, "Accounts",
            [
                F("account.code", "Account code"), F("account.name", "Account / party name"), F("account.path", "Account group"),
                F("report.from", "From date", FieldType.Date), F("report.to", "To date", FieldType.Date),
                F("doc.opening", "Opening balance", FieldType.Money), F("doc.debit", "Total debit", FieldType.Money),
                F("doc.credit", "Total credit", FieldType.Money), F("doc.closing", "Closing balance", FieldType.Money),
            ],
            [
                new("entries", "Entries",
                [
                    F("date", "Date", FieldType.Date), F("voucher", "Voucher no."), F("type", "Voucher type"), F("reference", "Reference"),
                    F("narration", "Narration"), F("against", "Against account"), F("debit", "Debit", FieldType.Money),
                    F("credit", "Credit", FieldType.Money), F("balance", "Balance", FieldType.Money),
                ]),
            ]),
    ];

    public static ReportSource? Get(string? key) => All.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>A field of the source, the company's, or a value typed when printing (<c>ask.key</c>).</summary>
    public static ReportField? Find(ReportSource source, string key, IReadOnlyList<ReportPrompt>? prompts)
    {
        if (key.StartsWith("ask.", StringComparison.OrdinalIgnoreCase))
            return prompts?.FirstOrDefault(p => p.Key.Equals(key[4..], StringComparison.OrdinalIgnoreCase)) is { } p ? F(key, p.Label) : null;
        return Company.FirstOrDefault(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? source.Find(key);
    }

    // ---- Company values ----

    public static ReportData Start(PrintLetterhead company, DateTime printedAt, string? printedBy) =>
        new ReportData { LogoDataUrl = company.LogoDataUrl }
            .Set("company.name", company.Name).Set("company.nameUr", company.NameUr).Set("company.tagline", company.Tagline)
            .Set("company.address", company.Address).Set("company.phone", company.Phone).Set("company.email", company.Email)
            .Set("company.website", company.Website).Set("company.ntn", company.Ntn).Set("company.strn", company.Strn)
            .Set("company.bank", company.BankDetails).Set("branch.name", company.BranchName ?? "Head office")
            .Set("branch.address", company.BranchAddress ?? company.Address).Set("printed", printedAt).Set("printedBy", printedBy);

    // ---- Real documents ----

    public static ReportData FromSale(ReportData d, SaleDetail s)
    {
        var walkIn = s.CustomerPartyId is null;
        var lines = s.Lines.OrderBy(l => l.LineNo).ToList();
        // A line that came back prints below 0, so the columns still add up to the bill.
        d.Lists["items"] = lines.Select((l, i) => ReportData.Row(("no", (decimal)(i + 1)), ("sku", l.VariantSku is { Length: > 0 } ? l.VariantSku : l.Sku),
            ("name", l.IsReturn ? $"{l.ProductName} (returned)" : l.ProductName), ("nameUr", l.ProductNameUr), ("variant", l.VariantName),
            ("qty", l.IsReturn ? -l.Qty : l.Qty), ("unit", l.UnitCode), ("rate", l.Rate), ("discount", l.IsReturn ? -l.DiscountAmount : l.DiscountAmount),
            ("amount", l.IsReturn ? -l.Amount : l.Amount), ("taxPercent", l.TaxPercent), ("tax", l.IsReturn ? -l.TaxAmount : l.TaxAmount))).ToList();
        var balance = s.Total - s.ReceivedAmount;
        decimal? previous = walkIn ? null : s.CustomerBalance;
        var isReturn = s.Kind == SaleKind.Return;
        return d.Set("doc.title", isReturn ? "Sales return" : "Sales invoice").Set("doc.number", s.InvoiceNo ?? "Draft").Set("doc.date", s.Date).Set("doc.dueDate", s.DueDate)
            .Set("doc.payment", isReturn ? "Credit note" : walkIn ? "Cash" : "Credit")
            .Set("doc.status", s.Status switch { SaleStatus.Draft => "Draft", SaleStatus.Cancelled => "Cancelled", _ => null })
            .Set("doc.store", s.StoreName).Set("doc.reference", s.CustomerRef).Set("doc.bilty", s.BiltyNo).Set("doc.vehicle", s.VehicleNo)
            .Set("branch.name", s.BranchName)
            .Set("customer.name", walkIn ? (s.WalkInName is { Length: > 0 } ? s.WalkInName : "Walk-in customer") : s.CustomerName)
            .Set("customer.nameUr", walkIn ? null : s.CustomerNameUr).Set("customer.address", walkIn ? null : s.CustomerAddress)
            .Set("customer.phone", walkIn ? s.WalkInPhone : s.CustomerPhone)
            .Set("customer.ntn", s.CustomerNtn).Set("customer.strn", s.CustomerStrn).Set("doc.tax", s.TaxTotal)
            .Set("doc.subtotal", s.Subtotal).Set("doc.discount", s.Discount).Set("doc.freight", s.Freight).Set("doc.total", s.Total)
            .Set("doc.received", s.ReceivedAmount).Set("doc.balance", balance).Set("doc.previousBalance", previous)
            .Set("doc.totalDue", previous is { } p ? p + balance : balance).Set("doc.qty", lines.Sum(l => l.IsReturn ? -l.Qty : l.Qty)).Set("doc.notes", s.Notes);
    }

    private static readonly Dictionary<string, string> VoucherLabels = new()
    {
        [VoucherTypes.CashReceipt] = "Cash receipt voucher", [VoucherTypes.CashPayment] = "Cash payment voucher",
        [VoucherTypes.BankReceipt] = "Bank receipt voucher", [VoucherTypes.BankPayment] = "Bank payment voucher",
        [VoucherTypes.Contra] = "Cash / bank transfer voucher", [VoucherTypes.Journal] = "Journal voucher",
        [VoucherTypes.Opening] = "Opening balances voucher", [VoucherTypes.ChequeReceived] = "Cheque received voucher",
        [VoucherTypes.ChequeIssued] = "Cheque issued voucher", [VoucherTypes.Stock] = "Stock voucher",
        [VoucherTypes.Purchase] = "Purchase voucher", [VoucherTypes.GoodsReceived] = "Goods received voucher", [VoucherTypes.PurchaseReturn] = "Purchase return voucher", [VoucherTypes.Sale] = "Sales voucher",
        [VoucherTypes.SaleReturn] = "Sales return voucher",
    };

    public static string VoucherTitle(string type) => VoucherLabels.GetValueOrDefault(type, $"{type} voucher");

    public static ReportData FromVoucher(ReportData d, VoucherPrint print)
    {
        var v = print.Voucher;
        d.Lists["lines"] = v.Lines.OrderBy(l => l.LineNo).Select((l, i) => ReportData.Row(("no", (decimal)(i + 1)), ("code", l.AccountCode),
            ("account", l.AccountName), ("narration", l.Narration), ("debit", l.Debit), ("credit", l.Credit),
            ("balance", print.ShowBalance ? print.Balances.GetValueOrDefault(l.AccountId) : null))).ToList();
        var status = v.Status == JournalStatus.Reversed
            ? "Reversed" + (v.ReversedBy is { } by ? $" by {by.VoucherNo}" : "")
            : v.ReversalOf is { } of ? $"Reversal of {of.VoucherNo}" : null;
        return d.Set("doc.title", VoucherTitle(v.VoucherType)).Set("doc.number", v.VoucherNo).Set("doc.date", v.Date)
            .Set("doc.type", VoucherTitle(v.VoucherType).Replace(" voucher", "")).Set("doc.status", status).Set("doc.reference", v.Reference)
            .Set("doc.narration", v.Narration).Set("doc.total", v.Amount).Set("doc.enteredBy", v.CreatedBy).Set("branch.name", v.BranchName);
    }

    public static ReportData FromLedger(ReportData d, LedgerView l)
    {
        d.Lists["entries"] = l.Rows.Select(r => ReportData.Row(("date", r.Date), ("voucher", r.VoucherNo), ("type", VoucherTitle(r.VoucherType).Replace(" voucher", "")),
            ("reference", r.Reference), ("narration", r.Narration), ("against", r.Against), ("debit", r.Debit), ("credit", r.Credit),
            ("balance", r.Balance))).ToList();
        return d.Set("account.code", l.Code).Set("account.name", l.Name).Set("account.path", l.Path).Set("report.from", l.From).Set("report.to", l.To)
            .Set("doc.opening", l.Opening).Set("doc.debit", l.Debit).Set("doc.credit", l.Credit).Set("doc.closing", l.Closing);
    }

    // ---- Sample data ----

    private static readonly (string Name, string Ur, string Sku, string Unit, decimal Rate)[] Products =
    [
        ("Brass door handle", "پیتل دروازے کا ہینڈل", "BR-HNG-01", "pcs", 850), ("Brass cabinet knob", "پیتل کیبنٹ ناب", "BR-KNB-02", "pcs", 120),
        ("Brass hinge", "پیتل قبضہ", "BR-HNG-03", "pair", 450), ("Brass tower bolt", "پیتل ٹاور بولٹ", "BR-TWB-04", "pcs", 380),
        ("Brass mortise lock", "پیتل مارٹیس لاک", "BR-LCK-05", "set", 2_650), ("Brass pull handle", "پیتل پل ہینڈل", "BR-PUL-06", "pcs", 1_150),
        ("Brass door stopper", "پیتل ڈور اسٹاپر", "BR-STP-07", "pcs", 290), ("Brass curtain bracket", "پیتل پردے کا بریکٹ", "BR-CRT-08", "pair", 340),
        ("Brass coat hook", "پیتل کوٹ ہک", "BR-HOK-09", "pcs", 210), ("Brass towel ring", "پیتل تولیہ رنگ", "BR-TWL-10", "pcs", 760),
    ];

    /// <summary>Sample values for a source, on the company's own letterhead, so a design is judged on real names and logo.</summary>
    public static ReportData Sample(string source, ReportData d, DateOnly today, SampleSize size)
    {
        var many = size == SampleSize.ManyRows;
        switch (source)
        {
            case SaleInvoice:
            {
                var count = many ? 40 : 4;
                var rows = new List<Dictionary<string, object?>>();
                decimal subtotal = 0, discounts = 0, qtyTotal = 0, tax = 0;
                for (var i = 0; i < count; i++)
                {
                    var p = Products[i % Products.Length];
                    var qty = (decimal)((i * 7 % 11 + 1) * (p.Unit == "set" ? 1 : 4));
                    var discount = i % 3 == 1 ? Math.Round(qty * p.Rate * 0.05m, 0) : 0;
                    subtotal += qty * p.Rate;
                    discounts += discount;
                    qtyTotal += qty;
                    var lineTax = Math.Round((qty * p.Rate - discount) * 0.18m, 2);
                    tax += lineTax;
                    rows.Add(ReportData.Row(("no", (decimal)(i + 1)), ("sku", p.Sku), ("name", p.Name), ("nameUr", p.Ur), ("variant", i % 2 == 0 ? "Antique" : "Gold"),
                        ("qty", qty), ("unit", p.Unit), ("rate", p.Rate), ("discount", discount), ("amount", qty * p.Rate - discount),
                        ("taxPercent", 18m), ("tax", lineTax)));
                }
                d.Lists["items"] = rows;
                var total = subtotal - discounts + 500 + tax;
                var received = Math.Round(total * 0.3m / 100, 0) * 100;
                return d.Set("doc.title", "Sales invoice").Set("doc.number", "SI-1024").Set("doc.date", today).Set("doc.dueDate", today.AddDays(30))
                    .Set("doc.payment", "Credit").Set("doc.store", "Main store").Set("doc.reference", "PO-778").Set("doc.bilty", "B-4521")
                    .Set("doc.vehicle", "LEA-1234").Set("customer.name", "Al-Madina Hardware").Set("customer.nameUr", "المدینہ ہارڈویئر")
                    .Set("customer.address", "Shop 12, Main Bazar, Lahore").Set("customer.phone", "0300-1234567")
                    .Set("doc.subtotal", subtotal).Set("doc.discount", discounts).Set("doc.freight", 500m).Set("doc.total", total).Set("doc.received", received)
                    .Set("doc.balance", total - received).Set("doc.previousBalance", 15_250m).Set("doc.totalDue", 15_250m + total - received)
                    .Set("doc.qty", qtyTotal).Set("doc.notes", "Deliver to the back gate.").Set("doc.tax", tax)
                    .Set("customer.ntn", "4567890-1").Set("customer.strn", "32-77-8761-234-56");
            }
            case Voucher:
            {
                string[] accounts = ["Brass sheet purchases", "Freight inward", "Labour charges", "Electricity", "Polish and chemicals", "Packing material"];
                var count = many ? 36 : 3;
                var rows = new List<Dictionary<string, object?>>();
                decimal total = 0;
                for (var i = 0; i < count; i++)
                {
                    var amount = (i * 13 % 50 + 4) * 500m;
                    total += amount;
                    rows.Add(ReportData.Row(("no", (decimal)(i + 1)), ("code", $"50{i % 6 + 1}0{i % 9 + 1}"), ("account", accounts[i % accounts.Length]),
                        ("narration", i % 2 == 0 ? "Bill 5521" : null), ("debit", amount), ("credit", 0m), ("balance", amount * 3)));
                }
                rows.Add(ReportData.Row(("no", (decimal)(count + 1)), ("code", "10101"), ("account", "Cash in hand"), ("narration", null), ("debit", 0m),
                    ("credit", total), ("balance", 182_500m)));
                d.Lists["lines"] = rows;
                return d.Set("doc.title", "Cash payment voucher").Set("doc.number", "CPV-0457").Set("doc.date", today).Set("doc.type", "Cash payment")
                    .Set("doc.reference", "INV-5521").Set("doc.narration", "Paid for brass sheet purchase").Set("doc.total", total).Set("doc.enteredBy", "Accounts");
            }
            case PartyLedger:
            {
                var from = new DateOnly(today.Year, today.Month, 1).AddMonths(-2);
                var count = many ? 90 : 12;
                var balance = 50_000m;
                var rows = new List<Dictionary<string, object?>>();
                decimal debit = 0, credit = 0;
                for (var i = 0; i < count; i++)
                {
                    var date = from.AddDays(i * (many ? 1 : 6) % Math.Max(1, today.DayNumber - from.DayNumber + 1));
                    var sale = i % 3 != 2;
                    var amount = (i * 17 % 40 + 5) * 1_000m;
                    var (dr, cr) = sale ? (amount, 0m) : (0m, amount);
                    balance += dr - cr;
                    (debit, credit) = (debit + dr, credit + cr);
                    rows.Add(ReportData.Row(("date", date), ("voucher", sale ? $"SI-{1001 + i}" : $"CRV-{301 + i}"), ("type", sale ? "Sales" : "Cash receipt"),
                        ("reference", sale ? $"PO-{700 + i}" : null), ("narration", sale ? "Brass fittings sold" : "Cash received"),
                        ("against", sale ? "Sales" : "Cash in hand"), ("debit", dr), ("credit", cr), ("balance", balance)));
                }
                d.Lists["entries"] = rows.OrderBy(r => (DateOnly)r["date"]!).ToList();
                // Re-run the balance in date order.
                var run = 50_000m;
                foreach (var r in d.Lists["entries"]) r["balance"] = run += (decimal)r["debit"]! - (decimal)r["credit"]!;
                return d.Set("account.code", "1201-014").Set("account.name", "Al-Madina Hardware").Set("account.path", "Assets / Receivables / Customers")
                    .Set("report.from", from).Set("report.to", today).Set("doc.opening", 50_000m).Set("doc.debit", debit).Set("doc.credit", credit)
                    .Set("doc.closing", 50_000m + debit - credit);
            }
            default:
                return d;
        }
    }
}
