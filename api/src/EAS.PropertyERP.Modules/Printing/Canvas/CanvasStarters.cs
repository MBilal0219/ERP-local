namespace EAS.PropertyERP.Modules.Printing.Canvas;

/// <summary>A ready design a template starts from: its key, the kind of document and what it shows.</summary>
public sealed record CanvasStarter(string Key, CanvasDocType Doc, string Label, string Description);

/// <summary>
/// The ready designs (module 01d document designer): sales invoice, voucher, blank letterhead and an empty page. Each is
/// built for the page it is asked for: the sheet layout (A4, scaled for A5 and custom sizes) or the receipt layout
/// (80 mm, scaled for 58 mm). Every part is its own element, so all of it can be moved and changed.
/// </summary>
public static class CanvasStarters
{
    public const string Accent = "#0F4C4C";
    public const string Ink = "#1F2A2A";
    public const string Muted = "#5B6461";
    public const string Rule = "#D9D6CE";
    private const decimal SheetWidth = 190, SheetHeight = 277, RollWidth = 76;

    public static readonly IReadOnlyList<CanvasStarter> All =
    [
        new("SalesInvoice", CanvasDocType.SaleInvoice, "Sales invoice", "Letterhead, invoice details, Bill to, item table, totals, QR and signatures."),
        new("Voucher", CanvasDocType.Voucher, "Voucher", "Voucher title and number, party, debit / credit table, total, narration and three signatures."),
        new("Letterhead", CanvasDocType.Letterhead, "Blank letterhead", "The company's name, logo and contact lines, with room to write a letter."),
        new("Blank", CanvasDocType.Letterhead, "Empty page", "Nothing on it: add every element yourself."),
    ];

    public static bool Exists(string? key) => All.Any(s => s.Key == key);

    /// <summary>A ready design on a page. <paramref name="doc"/> sets what an empty page is for (sample data).</summary>
    public static CanvasTemplate Build(string key, PageFormat format, PageOrientation orientation = PageOrientation.Portrait,
        decimal? width = null, decimal? height = null, CanvasDocType? doc = null)
    {
        var starter = All.FirstOrDefault(s => s.Key == key) ?? All[^1];
        var page = CanvasTemplates.Page(format, orientation, width, height);
        if (page.Thermal) page = page with { Height = starter.Key switch { "SalesInvoice" => 175, "Voucher" => 150, "Letterhead" => 90, _ => page.Height } };
        var roll = page.Thermal;
        List<CanvasElement> elements = starter.Key switch
        {
            "SalesInvoice" => roll ? ReceiptInvoice() : Invoice(),
            "Voucher" => roll ? ReceiptVoucher() : Voucher(),
            "Letterhead" => roll ? ReceiptLetterhead() : Letterhead(),
            _ => [],
        };
        var k = roll ? page.ContentWidth / RollWidth : Math.Min(page.ContentWidth / SheetWidth, page.ContentHeight / SheetHeight);
        var t = new CanvasTemplate(CanvasTemplates.CurrentVersion, starter.Key == "Blank" ? doc ?? CanvasDocType.Letterhead : starter.Doc, starter.Key, page,
            k == 1 ? elements : Scale(elements, k));
        return CanvasTemplates.Validate(t);
    }

    /// <summary>Everything made <paramref name="k"/> times as big: places, sizes, column widths; text by √k so it stays readable.</summary>
    public static List<CanvasElement> Scale(IEnumerable<CanvasElement> elements, decimal k)
    {
        var f = (decimal)Math.Sqrt((double)k);
        decimal S(decimal v) => Math.Round(v * k, 2);
        decimal F(decimal v) => Math.Max(4, Math.Round(v * f, 1));
        return elements.Select(e => e with
        {
            X = S(e.X), Y = S(e.Y), W = S(e.W), H = S(e.H),
            Style = e.Style is null ? null : e.Style with { FontSize = F(e.Style.FontSize), Padding = S(e.Style.Padding), Radius = S(e.Style.Radius) },
            Table = e.Table is null ? null : e.Table with
            {
                Columns = e.Table.Columns.Select(c => c with { Width = S(c.Width) }).ToList(),
                HeaderSize = F(e.Table.HeaderSize), BodySize = F(e.Table.BodySize), Padding = S(e.Table.Padding),
            },
        }).ToList();
    }

    // ---- sheet designs (A4 printable area: 190 × 277 mm) ----------------------------------------------------------------

    private static List<CanvasElement> Header(List<CanvasElement> l)
    {
        l.Add(Img("logo", 0, 0, 26, 20));
        l.Add(T("company-name", 30, 0, 88, 9, "{{company.name}}", 17, bold: true, color: Accent));
        l.Add(T("company-ur", 120, 0, 70, 13, "{{company.nameUr}}", 17, align: TextAlign.Right, color: Accent, font: CanvasFont.Urdu, dir: TextDirection.Rtl, lineHeight: 1.9m));
        l.Add(T("tagline", 30, 9.5m, 100, 5, "{{company.tagline}}", 8.5m, italic: true, color: Muted));
        l.Add(T("contact", 30, 14.5m, 160, 5, "{{company.address}} · {{company.phone}} · {{company.email}}", 8, color: Muted));
        l.Add(L("head-rule", 0, 22, 190, Accent, 1.5m));
        return l;
    }

    private static void Footer(List<CanvasElement> l)
    {
        l.Add(L("foot-rule", 0, 266, 190, Rule, 0.75m));
        l.Add(T("footer", 0, 268, 120, 5, "{{doc.footer}}", 8, color: Muted));
        l.Add(T("printed", 120, 268, 70, 4.5m, "Printed {{printed}}", 7.5m, align: TextAlign.Right, color: Muted));
        l.Add(new CanvasElement("page-no", ElementType.PageNumber, "Page number", 150, 272.5m, 40, 4, 0, false, false, null, "Page {page} of {pages}",
            new ElementStyle(FontSize: 7.5m, Color: Muted, Align: TextAlign.Right)));
    }

    private static void Fact(List<CanvasElement> l, string id, decimal x, decimal y, string label, string value)
    {
        l.Add(T($"{id}-label", x, y, 44, 4, label, 7.5m, color: Muted));
        l.Add(T($"{id}-value", x, y + 4, 44, 5, value, 9.5m, bold: true));
    }

    private static void Sum(List<CanvasElement> l, string id, decimal y, string label, string value, decimal size = 9, bool bold = false)
    {
        l.Add(T($"{id}-label", 125, y, 35, 5.5m, label, size, bold: bold));
        l.Add(T($"{id}-value", 160, y, 30, 5.5m, value, size, bold: bold, align: TextAlign.Right));
    }

    private static List<CanvasElement> Invoice()
    {
        var l = Header([]);
        l.Add(T("title", 0, 26, 100, 8, "SALES INVOICE", 15, bold: true, letterSpacing: 1));
        l.Add(T("number", 100, 26, 90, 8, "{{doc.number}}", 15, bold: true, align: TextAlign.Right, color: Accent));
        Fact(l, "date", 0, 37, "Date", "{{doc.date}}");
        Fact(l, "due", 48, 37, "Due date", "{{doc.dueDate}}");
        Fact(l, "store", 96, 37, "Store", "{{doc.store}}");
        Fact(l, "ref", 144, 37, "Your ref", "{{doc.reference}}");
        Fact(l, "bilty", 0, 47.5m, "Bilty no", "{{doc.bilty}}");
        Fact(l, "vehicle", 48, 47.5m, "Vehicle", "{{doc.vehicle}}");
        Fact(l, "payment", 96, 47.5m, "Payment", "{{doc.payment}}");
        l.Add(Box("billto-box", 0, 59, 118, 25));
        l.Add(T("billto-label", 3, 60.5m, 40, 4, "BILL TO", 7, bold: true, color: Muted, letterSpacing: 0.5m));
        l.Add(T("customer-name", 3, 64.5m, 112, 6, "{{customer.name}}", 11, bold: true));
        l.Add(T("customer-ur", 3, 70, 112, 8, "{{customer.nameUr}}", 11, align: TextAlign.Right, font: CanvasFont.Urdu, dir: TextDirection.Rtl, lineHeight: 1.8m));
        l.Add(T("customer-address", 3, 78.5m, 112, 5, "{{customer.address}} · {{customer.phone}}", 8, color: Muted));
        l.Add(Code("barcode", ElementType.Barcode, 122, 63, 40, 15, "{{doc.number}}"));
        l.Add(Code("qr", ElementType.Qr, 166, 59, 24, 24, "{{company.name}}\n{{doc.title}} {{doc.number}}\nDate {{doc.date}}\nAmount Rs {{doc.total|money}}"));
        l.Add(Table("items", 0, 89, 190, 60, "items", [
            Col("no", "#", null, "{{no}}", 8, TextAlign.Center),
            Col("name", "Item", "آئٹم", "{{name}}", 58),
            Col("name-ur", "Urdu name", "اردو نام", "{{nameUr}}", 40, TextAlign.Right, dir: TextDirection.Rtl),
            Col("qty", "Qty", "تعداد", "{{qty|qty}} {{unit}}", 20, TextAlign.Right),
            Col("rate", "Rate", "ریٹ", "{{rate}}", 20, TextAlign.Right, ValueFormat.Money),
            Col("discount", "Discount", "رعایت", "{{discount}}", 18, TextAlign.Right, ValueFormat.Money),
            Col("amount", "Amount", "رقم", "{{amount}}", 26, TextAlign.Right, ValueFormat.Money),
        ], stripe: "#F2F6F6"));
        l.Add(T("words", 0, 154, 115, 10, "{{doc.totalWords}}", 8.5m, italic: true, color: Muted));
        l.Add(T("notes-label", 0, 166, 115, 4, "NOTES", 7, bold: true, color: Muted, letterSpacing: 0.5m));
        l.Add(T("notes", 0, 170, 115, 10, "{{doc.notes}}", 8.5m));
        Sum(l, "subtotal", 154, "Subtotal", "{{doc.subtotal|money}}");
        Sum(l, "discount", 160, "Discount", "{{doc.discount|money}}");
        Sum(l, "freight", 166, "Freight", "{{doc.freight|money}}");
        l.Add(L("total-rule", 125, 172.5m, 65, Accent, 1.2m));
        Sum(l, "total", 174, "Total", "{{doc.total|money}}", 12, true);
        Sum(l, "received", 182, "Received", "{{doc.received|money}}");
        Sum(l, "balance", 188, "Balance", "{{doc.balance|money}}", 9.5m, true);
        Sum(l, "previous", 194, "Previous balance", "{{doc.previousBalance|money}}");
        Sum(l, "totaldue", 200, "Total due", "{{doc.totalDue|money}}", 10, true);
        l.Add(T("terms-label", 0, 214, 120, 4, "TERMS", 7, bold: true, color: Muted, letterSpacing: 0.5m));
        l.Add(T("terms", 0, 218, 120, 12, "{{doc.terms}}", 8));
        l.Add(Sign("sign-received", 0, 246, 60, "Received by"));
        l.Add(Sign("sign-authorised", 130, 246, 60, "Authorised signature"));
        Footer(l);
        return l;
    }

    private static List<CanvasElement> Voucher()
    {
        var l = Header([]);
        l.Add(T("title", 0, 26, 120, 8, "{{doc.title|upper}}", 15, bold: true, letterSpacing: 1));
        l.Add(T("number", 120, 26, 70, 8, "{{doc.number}}", 15, bold: true, align: TextAlign.Right, color: Accent));
        Fact(l, "date", 0, 37, "Date", "{{doc.date}}");
        Fact(l, "type", 48, 37, "Type", "{{doc.type}}");
        Fact(l, "ref", 96, 37, "Reference", "{{doc.reference}}");
        Fact(l, "amount", 144, 37, "Amount", "{{doc.total|money}}");
        l.Add(Box("party-box", 0, 48, 190, 15));
        l.Add(T("party-label", 3, 49.5m, 90, 4, "PAID TO / RECEIVED FROM", 7, bold: true, color: Muted, letterSpacing: 0.5m));
        l.Add(T("party", 3, 54, 184, 7, "{{doc.party}}", 11, bold: true));
        l.Add(Table("lines", 0, 68, 190, 58, "lines", [
            Col("no", "#", null, "{{no}}", 8, TextAlign.Center),
            Col("code", "Code", "کوڈ", "{{code}}", 20),
            Col("account", "Account", "اکاؤنٹ", "{{account}}", 62),
            Col("narration", "Narration", "تفصیل", "{{narration}}", 52),
            Col("debit", "Debit", "ڈیبٹ", "{{debit}}", 24, TextAlign.Right, ValueFormat.Money),
            Col("credit", "Credit", "کریڈٹ", "{{credit}}", 24, TextAlign.Right, ValueFormat.Money),
        ], borders: TableBorders.Grid));
        l.Add(T("words", 0, 131, 105, 9, "{{doc.totalWords}}", 8.5m, italic: true, color: Muted));
        l.Add(L("total-rule", 110, 130.5m, 80, Accent, 1.2m));
        l.Add(T("total-label", 110, 132, 32, 6, "Total", 11, bold: true));
        l.Add(T("total-value", 142, 132, 48, 6, "{{doc.total|money}}", 11, bold: true, align: TextAlign.Right));
        l.Add(Box("narration-box", 0, 145, 190, 22));
        l.Add(T("narration-label", 3, 146.5m, 90, 4, "NARRATION / REMARKS", 7, bold: true, color: Muted, letterSpacing: 0.5m));
        l.Add(T("narration", 3, 151, 184, 14, "{{doc.narration}}", 9));
        l.Add(T("entered", 0, 170, 100, 5, "Entered by {{doc.enteredBy}}", 8, color: Muted));
        l.Add(Sign("sign-prepared", 0, 246, 55, "Prepared by"));
        l.Add(Sign("sign-checked", 67.5m, 246, 55, "Checked by"));
        l.Add(Sign("sign-approved", 135, 246, 55, "Approved by"));
        Footer(l);
        return l;
    }

    private static List<CanvasElement> Letterhead()
    {
        List<CanvasElement> l =
        [
            Img("logo", 0, 0, 30, 24),
            T("company-name", 34, 2, 100, 11, "{{company.name}}", 22, bold: true, color: Accent),
            T("company-ur", 120, 0, 70, 15, "{{company.nameUr}}", 20, align: TextAlign.Right, color: Accent, font: CanvasFont.Urdu, dir: TextDirection.Rtl, lineHeight: 1.9m),
            T("tagline", 34, 14, 110, 5, "{{company.tagline}}", 9.5m, italic: true, color: Muted),
            T("tax", 34, 19.5m, 110, 4.5m, "NTN {{company.ntn}}", 8, color: Muted),
            L("head-rule", 0, 27, 190, Accent, 1.5m),
            L("foot-rule", 0, 264, 190, Accent, 0.75m),
            T("address", 0, 266, 190, 5, "{{company.address}}", 8.5m, align: TextAlign.Center, color: Muted),
            T("contact", 0, 271, 190, 5, "{{company.phone}} · {{company.email}} · {{company.website}}", 8, align: TextAlign.Center, color: Muted),
        ];
        return l;
    }

    // ---- receipt designs (80 mm roll printable width: 76 mm) ------------------------------------------------------------

    private static List<CanvasElement> RollHeader(List<CanvasElement> l)
    {
        l.Add(Img("logo", 28, 0, 20, 13));
        l.Add(T("company-name", 0, 14, 76, 6.5m, "{{company.name}}", 12, bold: true, align: TextAlign.Center, color: "#000000"));
        l.Add(T("company-ur", 0, 20.5m, 76, 9, "{{company.nameUr}}", 12, align: TextAlign.Center, color: "#000000", font: CanvasFont.Urdu, dir: TextDirection.Rtl, lineHeight: 1.8m));
        l.Add(T("contact", 0, 30, 76, 8, "{{company.address}}\n{{company.phone}}", 7.5m, align: TextAlign.Center, color: "#000000"));
        l.Add(L("head-rule", 0, 39.5m, 76, "#000000", 0.75m, StrokeStyle.Dashed));
        return l;
    }

    private static void RollSum(List<CanvasElement> l, string id, decimal y, string label, string value, decimal size = 8.5m, bool bold = false)
    {
        l.Add(T($"{id}-label", 0, y, 40, 5, label, size, bold: bold, color: "#000000"));
        l.Add(T($"{id}-value", 40, y, 36, 5, value, size, bold: bold, align: TextAlign.Right, color: "#000000"));
    }

    private static List<CanvasElement> ReceiptInvoice()
    {
        var l = RollHeader([]);
        l.Add(T("title", 0, 41, 76, 6, "SALES INVOICE", 10, bold: true, align: TextAlign.Center, color: "#000000"));
        l.Add(T("number", 0, 47, 76, 5, "{{doc.number}} · {{doc.date}}", 8.5m, align: TextAlign.Center, color: "#000000"));
        l.Add(T("customer-name", 0, 53, 76, 5, "{{customer.name}}", 8.5m, bold: true, color: "#000000"));
        l.Add(Table("items", 0, 60, 76, 28, "items", [
            Col("name", "Item", "آئٹم", "{{name}}", 40),
            Col("qty", "Qty", "تعداد", "{{qty|qty}}", 13, TextAlign.Right),
            Col("amount", "Amount", "رقم", "{{amount}}", 23, TextAlign.Right, ValueFormat.Money),
        ], header: "#FFFFFF", headerColor: "#000000", borders: TableBorders.Rows, borderColor: "#000000", body: 8, headerSize: 8, padding: 0.8m));
        l.Add(L("sum-rule", 0, 90, 76, "#000000", 0.75m, StrokeStyle.Dashed));
        RollSum(l, "subtotal", 91.5m, "Subtotal", "{{doc.subtotal|money}}");
        RollSum(l, "discount", 96.5m, "Discount", "{{doc.discount|money}}");
        RollSum(l, "total", 102, "Total", "{{doc.total|money}}", 11, true);
        RollSum(l, "received", 109, "Received", "{{doc.received|money}}");
        RollSum(l, "balance", 114, "Balance", "{{doc.balance|money}}", 8.5m, true);
        l.Add(L("foot-rule", 0, 120.5m, 76, "#000000", 0.75m, StrokeStyle.Dashed));
        l.Add(T("footer", 0, 122, 76, 5, "{{doc.footer}}", 8, align: TextAlign.Center, color: "#000000"));
        l.Add(Code("qr", ElementType.Qr, 26, 128, 24, 24, "{{company.name}}\n{{doc.number}}\nAmount Rs {{doc.total|money}}"));
        l.Add(T("printed", 0, 153, 76, 4, "Printed {{printed}}", 6.5m, align: TextAlign.Center, color: "#000000"));
        return l;
    }

    private static List<CanvasElement> ReceiptVoucher()
    {
        var l = RollHeader([]);
        l.Add(T("title", 0, 41, 76, 6, "{{doc.title|upper}}", 9.5m, bold: true, align: TextAlign.Center, color: "#000000"));
        l.Add(T("number", 0, 47, 76, 5, "{{doc.number}} · {{doc.date}}", 8.5m, align: TextAlign.Center, color: "#000000"));
        l.Add(T("party", 0, 53, 76, 5, "{{doc.party}}", 8.5m, bold: true, color: "#000000"));
        l.Add(Table("lines", 0, 60, 76, 26, "lines", [
            Col("account", "Account", "اکاؤنٹ", "{{account}}", 40),
            Col("debit", "Dr", "ڈیبٹ", "{{debit}}", 18, TextAlign.Right, ValueFormat.Money),
            Col("credit", "Cr", "کریڈٹ", "{{credit}}", 18, TextAlign.Right, ValueFormat.Money),
        ], header: "#FFFFFF", headerColor: "#000000", borders: TableBorders.Rows, borderColor: "#000000", body: 8, headerSize: 8, padding: 0.8m));
        l.Add(L("sum-rule", 0, 88, 76, "#000000", 0.75m, StrokeStyle.Dashed));
        RollSum(l, "total", 89.5m, "Total", "{{doc.total|money}}", 10.5m, true);
        l.Add(T("narration", 0, 97, 76, 12, "{{doc.narration}}", 8, color: "#000000"));
        l.Add(Sign("sign-received", 8, 118, 60, "Signature"));
        l.Add(T("printed", 0, 134, 76, 4, "Printed {{printed}}", 6.5m, align: TextAlign.Center, color: "#000000"));
        return l;
    }

    private static List<CanvasElement> ReceiptLetterhead()
    {
        var l = RollHeader([]);
        l.Add(T("tagline", 0, 41, 76, 5, "{{company.tagline}}", 8, italic: true, align: TextAlign.Center, color: "#000000"));
        return l;
    }

    // ---- element helpers --------------------------------------------------------------------------------------------------

    private static CanvasElement T(string id, decimal x, decimal y, decimal w, decimal h, string text, decimal size, bool bold = false, bool italic = false,
        TextAlign align = TextAlign.Left, string color = Ink, CanvasFont font = CanvasFont.Sans, TextDirection dir = TextDirection.Auto,
        decimal lineHeight = 1.3m, decimal letterSpacing = 0) =>
        new(id, ElementType.Text, null, x, y, w, h, 0, false, false, null, text,
            new ElementStyle(font, size, bold, italic, false, color, null, align, VerticalAlign.Top, dir, lineHeight, letterSpacing));

    private static CanvasElement L(string id, decimal x, decimal y, decimal w, string color, decimal thickness, StrokeStyle style = StrokeStyle.Solid) =>
        new(id, ElementType.Line, null, x, y, w, 1, 0, false, false, null, null,
            new ElementStyle(BorderWidth: thickness, BorderColor: color, BorderStyle: style));

    private static CanvasElement Box(string id, decimal x, decimal y, decimal w, decimal h) =>
        new(id, ElementType.Rect, null, x, y, w, h, 0, false, false, null, null, new ElementStyle(BorderWidth: 0.75m, BorderColor: Rule, Radius: 1.5m));

    private static CanvasElement Img(string id, decimal x, decimal y, decimal w, decimal h) =>
        new(id, ElementType.Image, "Company logo", x, y, w, h, 0, false, false, null, null, new ElementStyle(), new ImageSettings("logo"));

    private static CanvasElement Code(string id, ElementType type, decimal x, decimal y, decimal w, decimal h, string value) =>
        new(id, type, null, x, y, w, h, 0, false, false, null, value, new ElementStyle(), Code: new CodeSettings(ShowText: type == ElementType.Barcode));

    private static CanvasElement Sign(string id, decimal x, decimal y, decimal w, string label) =>
        new(id, ElementType.Signature, null, x, y, w, 12, 0, false, false, null, label,
            new ElementStyle(FontSize: 8.5m, Align: TextAlign.Center, BorderWidth: 0.75m, BorderColor: Ink));

    private static TableColumn Col(string id, string header, string? ur, string value, decimal width, TextAlign align = TextAlign.Left,
        ValueFormat format = ValueFormat.Text, TextDirection dir = TextDirection.Auto) => new(id, header, ur, value, width, align, format, dir);

    private static CanvasElement Table(string id, decimal x, decimal y, decimal w, decimal h, string source, List<TableColumn> columns,
        string header = Accent, string headerColor = "#FFFFFF", TableBorders borders = TableBorders.Rows, string borderColor = Rule, string? stripe = null,
        decimal body = 9, decimal headerSize = 8.5m, decimal padding = 1.2m) =>
        new(id, ElementType.Table, null, x, y, w, h, 0, false, false, null, null, new ElementStyle(),
            Table: new TableSettings(source, columns, header, headerColor, headerSize, true, false, body, Ink, stripe, borders, borderColor, 0.75m, padding));
}
