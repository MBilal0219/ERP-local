using EAS.PropertyERP.Core.Printing;

namespace EAS.PropertyERP.Modules.Printing.Reports;

/// <summary>
/// The ready designs: each data source's default report (its templates on A4, A5 and receipt rolls), a blank template, and
/// the letterhead every company starts with. Designed on A4; the other papers are the same design fitted to their width.
/// </summary>
public static class ReportStarters
{
    /// <summary>The default reports every company has (they can be changed, not deleted). Key = the source's key.</summary>
    public static readonly IReadOnlyList<(string Source, string Name)> Defaults =
    [
        (ReportSources.SaleInvoice, "Sale invoice"), (ReportSources.Voucher, "Voucher"), (ReportSources.PartyLedger, "Party ledger"),
    ];

    public static decimal DefaultMargin(PaperSize paper) => paper switch
    {
        PaperSize.A5 => 8, PaperSize.B5 => 9, PaperSize.Thermal80 => 3, PaperSize.Thermal58 => 2, _ => 10,
    };

    private static string Label(PaperSize p) => p switch
    {
        PaperSize.A5 => "A5", PaperSize.B5 => "B5", PaperSize.Thermal80 => "80 mm receipt", PaperSize.Thermal58 => "58 mm receipt", _ => "A4",
    };

    /// <summary>A source's default report, with all its templates.</summary>
    public static ReportPack Pack(string source)
    {
        List<ReportTemplate> templates = source switch
        {
            ReportSources.SaleInvoice =>
            [
                Invoice() with { Name = "A4 invoice", IsDefault = true },
                Fit(Invoice(), PaperSize.A5, PageOrientation.Portrait) with { Name = "A5 invoice", Theme = ReportTheme.Classic, Accent = "#1F2A2A" },
                Receipt() with { Name = "80 mm receipt" },
                Fit(Receipt(), PaperSize.Thermal58, PageOrientation.Portrait) with { Name = "58 mm receipt", Active = false },
                // Last, so the ids above (t1–t4) stay what printed documents already name.
                Fit(Invoice(), PaperSize.B5, PageOrientation.Portrait) with { Name = "B5 invoice", Active = false },
            ],
            ReportSources.Voucher =>
            [
                Voucher() with { Name = "A4 voucher", IsDefault = true },
                Fit(Voucher(), PaperSize.A5, PageOrientation.Portrait) with { Name = "A5 voucher" },
            ],
            ReportSources.PartyLedger =>
            [
                Ledger() with { Name = "A4 statement", IsDefault = true },
                Fit(Ledger(), PaperSize.A5, PageOrientation.Portrait) with { Name = "A5 statement", Active = false },
            ],
            _ => new List<ReportTemplate> { Blank(source, PaperSize.A4, PageOrientation.Portrait) },
        };
        // Fixed ids, so a document printed before the company's copy is saved names the same templates every time.
        templates = templates.Select((t, i) => t with { Id = $"t{i + 1}" }).ToList();
        return ReportRules.Validate(new ReportPack(ReportRules.CurrentVersion, source, templates, []));
    }

    /// <summary>
    /// One template to start a tab with: the source's ready design on that paper, or a blank one (a title and the bands of
    /// its first list, nothing else).
    /// </summary>
    public static ReportTemplate Template(string source, PaperSize paper, PageOrientation orientation, bool blank)
    {
        if (blank) return Blank(source, paper, orientation);
        var pack = Pack(source);
        var thermal = paper is PaperSize.Thermal80 or PaperSize.Thermal58;
        var basis = pack.Templates.FirstOrDefault(t => t.Paper == paper && t.Orientation == orientation)
            ?? (thermal ? pack.Templates.FirstOrDefault(t => t.Thermal) : null)
            ?? pack.Templates[0];
        var t = basis.Paper == paper && basis.Orientation == orientation ? basis : Fit(basis, paper, orientation);
        return t with { Id = NewId(), Name = Label(paper), Active = true, IsDefault = false };
    }

    public static ReportTemplate Blank(string source, PaperSize paper, PageOrientation orientation)
    {
        var s = ReportSources.Get(source) ?? ReportSources.All[0];
        var thermal = paper is PaperSize.Thermal80 or PaperSize.Thermal58;
        var margin = DefaultMargin(paper);
        var width = ReportRules.Sheet(paper, orientation).W - 2 * margin;
        var b = new B();
        var top = new ReportBand(thermal ? 14 : 20, [b.Text(0, 2, width, 8, s.Label, thermal ? 11 : 15, true, thermal ? TextAlign.Center : TextAlign.Left)]);
        var sections = s.Lists.Take(1).Select(l => new ReportSection("s1", l.Key, ReportBand.Empty(thermal ? 5 : 8), ReportBand.Empty(thermal ? 5 : 7), [])).ToList();
        return new ReportTemplate(NewId(), Label(paper), true, false, paper, thermal ? PageOrientation.Portrait : orientation, margin,
            thermal ? ReportTheme.Compact : ReportTheme.Modern, "#0F4C4C", !thermal, top, sections, ReportBand.Empty(thermal ? 10 : 20), ReportBand.Empty());
    }

    /// <summary>
    /// A list as the screen shows it (list export, PDF), always portrait so the table is exactly as wide as the letterhead's
    /// body: its title and filter line, one column per visible column (width by <paramref name="weights"/>), rows from the
    /// <c>rows</c> list (<c>rows.c0</c>, <c>rows.c1</c>…). More columns or a smaller sheet = smaller text; long
    /// values wrap inside their column.
    /// </summary>
    public static ReportTemplate ListTable(PaperSize paper, IReadOnlyList<(string Heading, bool Right)> cols, IReadOnlyList<decimal> weights, bool subtitle,
        bool letterhead)
    {
        var b = new B();
        var margin = DefaultMargin(paper);
        var width = ReportRules.Sheet(paper, PageOrientation.Portrait).W - 2 * margin;
        var size = Math.Max(6m, (paper == PaperSize.A4 ? 8m : 7m) - (cols.Count > 8 ? 1m : cols.Count > 6 ? 0.5m : 0m));
        var total = weights.Sum();
        var (head, row, _) = Columns(b,
            cols.Select((c, i) => new Col(c.Heading, $"rows.c{i}", Math.Round(width * weights[i] / total, 2), c.Right ? TextAlign.Right : TextAlign.Left)),
            size, Math.Round(size * 0.8m, 1), size);
        // Title and filter line are fields, not text: typed text would fill {{placeholders}}.
        var title = paper == PaperSize.A4 ? 15m : 12m;
        var top = new List<ReportElement> { b.Field(0, 1, width, title * 0.53m, "list.title", title, true) };
        if (subtitle) top.Add(b.Field(0, 2 + title * 0.6m, width, 4.5m, "list.subtitle", size + 0.5m, color: "#6B7280"));
        // No page footer: the owner wants nothing outside the letterhead's body (printed time and page numbers sat in the margin).
        return new ReportTemplate(NewId(), "List", true, false, paper, PageOrientation.Portrait, margin, ReportTheme.Minimal, "#0F4C4C", letterhead,
            new ReportBand(title * 0.6m + (subtitle ? 8 : 3), top), [new ReportSection("s1", "rows", head, row, [])], ReportBand.Empty(), ReportBand.Empty());
    }

    /// <summary>
    /// A product's profile (item master "Product info print"), portrait on the letterhead: name, SKU and Urdu name, its fields in
    /// two columns of label / value (<c>p.f0</c>…, labels as typed text), the picture on the right, the units with their prices
    /// (<c>units</c> list), and its barcode and system QR at the end.
    /// </summary>
    public static ReportTemplate ProductProfile(PaperSize paper, IReadOnlyList<string> labels, string? picture, bool letterhead)
    {
        var b = new B();
        var margin = DefaultMargin(paper);
        var width = ReportRules.Sheet(paper, PageOrientation.Portrait).W - 2 * margin;
        var size = paper == PaperSize.A4 ? 8.5m : 7.5m;
        var pic = picture is null ? 0 : Math.Round(width * 0.22m, 1);
        var textW = width - pic - (pic > 0 ? 4 : 0);
        var top = new List<ReportElement>
        {
            b.Field(0, 0, textW, 8, "p.name", 15, true),
            b.Field(0, 8.5m, textW / 2, 5, "p.sku", 10, color: "#6B7280"),
            b.Urdu(textW / 2, 7, textW / 2, 8, null, "p.nameUr", 13),
        };
        if (picture is not null) top.Add(new ReportElement("pic", ElementKind.Image, width - pic, 0, pic, pic, Image: picture));
        var col = textW / 2;
        var rowH = size * 0.62m;
        for (var i = 0; i < labels.Count; i++)
        {
            var (x, y) = (i % 2 * col, 17 + i / 2 * rowH);
            top.Add(b.Text(x, y, col * 0.42m, rowH, labels[i], size, true, color: "#6B7280"));
            top.Add(b.Field(x + col * 0.42m, y, col * 0.56m, rowH, $"p.f{i}", size));
        }
        var topH = Math.Max(17 + (labels.Count + 1) / 2 * rowH, pic) + 6;
        top.Add(b.Text(0, topH - 5, width, 5, "Units and prices", size + 1.5m, true));
        var (head, row, _) = Columns(b,
            [
                new Col("Unit", "units.unit", width * 0.16m), new Col("One holds", "units.holds", width * 0.36m),
                new Col("Retail", "units.retail", width * 0.16m, TextAlign.Right), new Col("Wholesale", "units.wholesale", width * 0.16m, TextAlign.Right),
                new Col("Dealer", "units.dealer", width * 0.16m, TextAlign.Right),
            ], 7.5m, 6.5m, size);
        var bottom = new ReportBand(30,
        [
            new ReportElement("bc", ElementKind.Barcode, 0, 8, 70, 18, Text: "{{p.barcode}}"),
            new ReportElement("qr", ElementKind.Qr, width - 22, 4, 22, 22, Text: "{{p.qr}}"),
        ]);
        return new ReportTemplate(NewId(), "Product profile", true, false, paper, PageOrientation.Portrait, margin, ReportTheme.Minimal, "#0F4C4C", letterhead,
            new ReportBand(topH + 1, top), [new ReportSection("s1", "units", head, row, [])], bottom, ReportBand.Empty());
    }

    public static string NewId() => "t" + Guid.NewGuid().ToString("N")[..10];

    // ---- Fitting a design to another paper ----

    /// <summary>
    /// The same design on another paper: every position, size, band height and font scaled to the new width (fonts never
    /// below what prints readably). Receipts get the compact theme and no letterhead.
    /// </summary>
    public static ReportTemplate Fit(ReportTemplate t, PaperSize paper, PageOrientation orientation)
    {
        var thermal = paper is PaperSize.Thermal80 or PaperSize.Thermal58;
        if (thermal) orientation = PageOrientation.Portrait;
        var margin = DefaultMargin(paper);
        var k = (ReportRules.Sheet(paper, orientation).W - 2 * margin) / ReportRules.ContentWidth(t);
        ReportBand Band(ReportBand b) => b with { Height = R(b.Height * k), Elements = b.Elements.Select(e => Scale(e, k)).ToList() };
        return t with
        {
            Paper = paper, Orientation = orientation, Margin = margin, Letterhead = t.Letterhead && !thermal,
            Theme = thermal ? ReportTheme.Compact : t.Theme == ReportTheme.Compact ? ReportTheme.Modern : t.Theme,
            Top = Band(t.Top), Bottom = Band(t.Bottom), Footer = Band(t.Footer),
            Sections = t.Sections.Select(s => s with
            {
                Headings = Band(s.Headings), Row = Band(s.Row),
                Groups = s.Groups.Select(g => g with { Head = Band(g.Head), Foot = Band(g.Foot) }).ToList(),
            }).ToList(),
        };
    }

    private static ReportElement Scale(ReportElement e, decimal k) => e with
    {
        X = R(e.X * k), Y = R(e.Y * k), W = R(e.W * k), H = R(e.H * k),
        Size = e.Size is { } s ? Math.Max(e.Font == ReportFont.Urdu ? 7 : 6, R(s * k)) : null,
        Padding = R(e.Padding * k), Radius = R(e.Radius * k),
    };

    private static decimal R(decimal v) => Math.Round(v, 2);

    // ---- The designs ----

    /// <summary>Builds elements with ids unique within one template.</summary>
    private sealed class B
    {
        private int n;
        private string Id() => $"e{++n}";

        public ReportElement Text(decimal x, decimal y, decimal w, decimal h, string text, decimal? size = null, bool bold = false,
            TextAlign align = TextAlign.Left, string? color = null) =>
            new(Id(), ElementKind.Text, x, y, w, h, Text: text, Size: size, Bold: bold, Align: align, Color: color);

        public ReportElement Urdu(decimal x, decimal y, decimal w, decimal h, string? text, string? field, decimal size, TextAlign align = TextAlign.Right) =>
            new(Id(), field is null ? ElementKind.Text : ElementKind.Field, x, y, w, h, Text: text, Field: field, Font: ReportFont.Urdu, Size: size,
                Align: align, Dir: TextDirection.Rtl);

        public ReportElement Field(decimal x, decimal y, decimal w, decimal h, string field, decimal? size = null, bool bold = false,
            TextAlign align = TextAlign.Left, Aggregate aggregate = Aggregate.None, FieldFormat format = FieldFormat.Auto, string? prefix = null,
            string? showIf = null, string? color = null, string? dateFormat = null, bool blankZero = false) =>
            new(Id(), ElementKind.Field, x, y, w, h, Field: field, Size: size, Bold: bold, Align: align, Aggregate: aggregate, Format: format,
                Prefix: prefix, ShowIf: showIf, Color: color, DateFormat: dateFormat, BlankZero: blankZero);

        public ReportElement Line(decimal x, decimal y, decimal w, decimal thickness = 0.75m, string? color = null, StrokeStyle style = StrokeStyle.Solid) =>
            new(Id(), ElementKind.Line, x, y, w, 0, Border: thickness, BorderColor: color, BorderStyle: style);

        public ReportElement Box(decimal x, decimal y, decimal w, decimal h, string? fill, decimal border = 0, string? color = null, decimal radius = 0) =>
            new(Id(), ElementKind.Box, x, y, w, h, Fill: fill, Border: border, BorderColor: color, Radius: radius);

        public ReportElement Logo(decimal x, decimal y, decimal w, decimal h) => new(Id(), ElementKind.Image, x, y, w, h, Image: "logo");

        public ReportElement Qr(decimal x, decimal y, decimal size, string text) => new(Id(), ElementKind.Qr, x, y, size, size, Text: text);

        public ReportElement Barcode(decimal x, decimal y, decimal w, decimal h, string text) => new(Id(), ElementKind.Barcode, x, y, w, h, Text: text);

        public ReportElement PageNumber(decimal x, decimal y, decimal w, TextAlign align) =>
            new(Id(), ElementKind.PageNumber, x, y, w, 4, Text: "Page {page} of {pages}", Size: 7.5m, Align: align, Color: "#6B7280");

        /// <summary>A label on the left and its value on the right of one line ("Invoice no.  SI-1024").</summary>
        public IEnumerable<ReportElement> Pair(decimal x, decimal y, decimal labelW, decimal valueW, string label, string field, decimal size,
            bool bold = false, string? showIf = null)
        {
            yield return new ReportElement(Id(), ElementKind.Text, x, y, labelW, size * 0.5m, Text: label, Size: size, Color: "#6B7280", ShowIf: showIf);
            yield return Field(x + labelW, y, valueW, size * 0.5m, field, size, bold, TextAlign.Right, showIf: showIf);
        }
    }

    /// <summary>A column of a list: heading, the field its rows show, width in mm, alignment.</summary>
    private sealed record Col(string Heading, string Field, decimal W, TextAlign Align = TextAlign.Left);

    /// <summary>Headings band and row band for columns side by side (each heading over its field).</summary>
    private static (ReportBand Headings, ReportBand Row, Dictionary<string, (decimal X, decimal W)> At) Columns(
        B b, IEnumerable<Col> cols, decimal headH, decimal rowH, decimal size, List<ReportElement>? extraRow = null)
    {
        var heads = new List<ReportElement>();
        var cells = new List<ReportElement>();
        var at = new Dictionary<string, (decimal, decimal)>();
        decimal x = 0;
        foreach (var c in cols)
        {
            heads.Add(b.Text(x + 1, 1.5m, c.W - 2, headH - 2.5m, c.Heading, size, true, c.Align));
            if (c.Field.Length > 0) cells.Add(b.Field(x + 1, 1.2m, c.W - 2, rowH - 2, c.Field, size, false, c.Align, blankZero: c.Align == TextAlign.Right));
            at[c.Field.Length > 0 ? c.Field : c.Heading] = (x, c.W);
            x += c.W;
        }
        if (extraRow is not null) cells.AddRange(extraRow);
        return (new ReportBand(headH, heads), new ReportBand(rowH, cells), at);
    }

    private static ReportTemplate Make(string name, PaperSize paper, ReportTheme theme, ReportBand top, ReportSection section, ReportBand bottom,
        ReportBand footer, bool letterhead = true, string accent = "#0F4C4C") =>
        new(NewId(), name, true, false, paper, PageOrientation.Portrait, DefaultMargin(paper), theme, accent, letterhead, top, [section], bottom, footer);

    /// <summary>
    /// Sale invoice, A4 (after the eas-accounts invoice): the shop's name and address on the left, the title and invoice facts
    /// on the right over a heavy rule; Bill to and Document reference boxes; the items; remarks and words beside the totals,
    /// the grand total between two rules; signatures. Colours come from the report's accent. A5 and B5 are this, fitted.
    /// </summary>
    private static ReportTemplate Invoice()
    {
        var b = new B();
        const string ink = "#1F2A2A", grey = "#6B7280", boxFill = "#F7F9F9", boxLine = "#D5DBDB";
        var top = new List<ReportElement>
        {
            b.Field(0, 0, 115, 9, "company.name", 17, true),
            b.Urdu(0, 9, 115, 7, null, "company.nameUr", 10, TextAlign.Left),
            b.Field(0, 16, 115, 4, "company.tagline", 7.5m, color: grey),
            b.Field(0, 20, 115, 4, "company.address", 8, color: grey),
            b.Field(0, 24, 115, 4, "company.phone", 8, prefix: "Phone: ", color: grey),
            b.Field(0, 28, 115, 4, "company.ntn", 8, prefix: "NTN: ", color: grey, showIf: "company.ntn"),
            b.Field(115, 0, 75, 8, "doc.title", 15, true, TextAlign.Right, format: FieldFormat.Upper, color: "#0F4C4C"),
            b.Field(115, 8.5m, 75, 5, "doc.status", 9, true, TextAlign.Right, color: "#B42318", showIf: "doc.status"),
            b.Line(0, 34, 190, 1.2m, ink),
        };
        decimal y = 14;
        foreach (var (label, field) in new[] { ("Invoice no.", "doc.number"), ("Date", "doc.date"), ("Due date", "doc.dueDate"), ("Payment", "doc.payment") })
        {
            top.AddRange(b.Pair(125, y, 28, 37, label, field, 8.5m, field == "doc.number"));
            y += 5;
        }
        top.AddRange(
        [
            b.Box(0, 37, 93, 24, boxFill, 0.3m, boxLine, 1.5m),
            b.Text(3, 39, 87, 4, "BILL TO", 7, true, color: grey),
            b.Field(3, 43.5m, 87, 5, "customer.name", 10, true),
            b.Field(3, 49, 87, 4, "customer.address", 8),
            b.Field(3, 53.5m, 87, 4, "customer.phone", 8, prefix: "Contact: "),
            b.Box(97, 37, 93, 24, boxFill, 0.3m, boxLine, 1.5m),
            b.Text(100, 39, 87, 4, "DOCUMENT REFERENCE", 7, true, color: grey),
        ]);
        y = 43.5m;
        foreach (var (label, field) in new[] { ("Customer ref", "doc.reference"), ("Bilty / vehicle", "doc.bilty"), ("Store", "doc.store") })
        {
            top.AddRange(b.Pair(100, y, 28, 59, label, field, 8));
            y += 5;
        }
        var (head, row, _) = Columns(b,
            [
                new Col("#", "items.no", 9), new Col("Item / description", "", 79), new Col("Qty", "items.qty", 18, TextAlign.Right), new Col("Unit", "items.unit", 14),
                new Col("Rate", "items.rate", 22, TextAlign.Right), new Col("Disc.", "items.discount", 20, TextAlign.Right),
                new Col("Total", "items.amount", 28, TextAlign.Right),
            ], 8, 9, 8.5m,
            [
                b.Field(10, 1.2m, 77, 4.5m, "items.name", 8.5m, true),
                b.Field(10, 5, 40, 3.5m, "items.sku", 6.5m, color: grey),
                b.Urdu(50, 4.4m, 37, 4.6m, null, "items.nameUr", 7.5m),
            ]);
        var bottom = new List<ReportElement>
        {
            b.Text(0, 3, 100, 4, "AMOUNT IN WORDS", 7, true, color: grey),
            b.Field(0, 7, 100, 9, "doc.total", 8.5m, format: FieldFormat.Words),
            b.Text(0, 18, 100, 4, "REMARKS", 7, true, color: grey),
            b.Field(0, 22, 100, 10, "doc.notes", 8),
            b.Text(0, 34, 100, 9, "Goods once sold will not be taken back. Please check the goods on delivery.", 7.5m, color: grey),
        };
        // Every line always prints: a hidden one would leave a gap (bands keep their places).
        y = 3;
        foreach (var (label, field, big) in new[]
                 {
                     ("Subtotal", "doc.subtotal", false), ("Discount", "doc.discount", false), ("Freight", "doc.freight", false), ("Sales tax", "doc.tax", false),
                     ("Invoice total", "doc.total", true), ("Received", "doc.received", false), ("Balance", "doc.balance", false),
                     ("Previous balance", "doc.previousBalance", false), ("Total due", "doc.totalDue", true),
                 })
        {
            if (big)
            {
                y += 1.5m;
                bottom.Add(b.Line(110, y - 1.3m, 80, 1, ink));
                bottom.AddRange(b.Pair(112, y, 40, 38, label, field, 10, true));
                bottom.Add(b.Line(110, y + 5, 80, 1, ink));
                y += 7.5m;
            }
            else
            {
                bottom.AddRange(b.Pair(112, y, 40, 38, label, field, 8.5m));
                y += 5;
            }
        }
        y = Math.Max(y, 44);
        // The bill's number to scan (a return finds the invoice) and a QR to check it, above "Received by".
        bottom.Add(b.Qr(0, 46, 22, "{{company.name}} {{doc.number}} {{doc.total|money}}"));
        bottom.Add(b.Barcode(26, 49, 60, 14, "{{doc.number}}"));
        bottom.Add(b.Line(0, y + 16, 55));
        bottom.Add(b.Text(0, y + 17, 55, 4, "Received by", 8, align: TextAlign.Center));
        bottom.Add(b.Line(135, y + 16, 55));
        bottom.Add(b.Text(135, y + 17, 55, 4, "Authorised signature", 8, align: TextAlign.Center));
        var footer = new ReportBand(6, [b.Field(0, 1, 100, 4, "printed", 7.5m, prefix: "Printed ", color: grey, dateFormat: "dd-MMM-yyyy HH:mm"), b.PageNumber(110, 1, 80, TextAlign.Right)]);
        return Make("A4 invoice", PaperSize.A4, ReportTheme.Modern, new ReportBand(64, top), new ReportSection("s1", "items", head, row, []),
            new ReportBand(y + 22, bottom), footer, letterhead: false);
    }

    /// <summary>Sale invoice on an 80 mm roll: the shop's name on top, two lines per item, totals, a thank-you and a QR.</summary>
    /// <summary>
    /// Sale receipt, 80 mm (the POS slip): logo and name in the middle, the bill's facts as label / value lines, items as
    /// Product · Qty · Total, the totals with TOTAL large, a thank-you line and a QR to check the bill.
    /// </summary>
    private static ReportTemplate Receipt()
    {
        var b = new B();
        const decimal w = 74;
        var top = new List<ReportElement>
        {
            b.Logo(31, 0, 12, 10),
            b.Field(0, 10.5m, w, 6, "company.name", 12, true, TextAlign.Center),
            b.Urdu(0, 16.5m, w, 6.5m, null, "company.nameUr", 9, TextAlign.Center),
            b.Field(0, 23, w, 4, "company.address", 7, align: TextAlign.Center),
            b.Field(0, 27, w, 4, "company.phone", 7, align: TextAlign.Center, prefix: "Ph: "),
            b.Line(0, 32, w, 0.75m, null, StrokeStyle.Dashed),
            b.Field(0, 33.5m, w, 5, "doc.title", 9.5m, true, TextAlign.Center, format: FieldFormat.Upper),
            b.Field(0, 38.5m, w, 4, "doc.status", 8, true, TextAlign.Center, color: "#B42318", showIf: "doc.status"),
        };
        decimal y = 43;
        foreach (var (label, field) in new[] { ("Bill no.", "doc.number"), ("Date", "doc.date"), ("Customer", "customer.name"), ("Payment", "doc.payment") })
        {
            top.AddRange(b.Pair(0, y, 24, 50, label, field, 7.5m, field == "doc.number"));
            y += 4;
        }
        var head = new ReportBand(5,
        [
            b.Text(0, 0.8m, 44, 3.5m, "Product", 7, true), b.Text(44, 0.8m, 12, 3.5m, "Qty", 7, true, TextAlign.Center),
            b.Text(56, 0.8m, 18, 3.5m, "Total", 7, true, TextAlign.Right),
        ]);
        // Rows do not grow: the name gets two lines, the rate sits under them.
        var row = new ReportBand(11,
        [
            b.Field(0, 0.5m, 44, 7, "items.name", 7.5m, true),
            b.Text(0, 7.3m, 44, 3.4m, "@ {{items.rate|money}} / {{items.unit}}", 6.5m, color: "#6B7280"),
            b.Text(44, 0.5m, 12, 4, "{{items.qty|qty}}", 7.5m, align: TextAlign.Center),
            b.Field(56, 0.5m, 18, 4, "items.amount", 7.5m, true, TextAlign.Right),
        ]);
        var bottom = new List<ReportElement> { b.Line(0, 1, w, 0.75m, null, StrokeStyle.Dashed) };
        decimal by = 2.5m;
        // Every line always prints: a hidden one would leave a gap (bands keep their places).
        foreach (var (label, field, big) in new[]
                 {
                     ("Subtotal", "doc.subtotal", false), ("Discount", "doc.discount", false), ("Freight", "doc.freight", false), ("Sales tax", "doc.tax", false),
                     ("TOTAL", "doc.total", true), ("Paid", "doc.received", false), ("Balance", "doc.balance", false),
                 })
        {
            bottom.AddRange(b.Pair(0, by, 40, 34, label, field, big ? 10 : 7.5m, big));
            by += big ? 6 : 4;
        }
        bottom.Add(b.Line(0, by + 1, w, 0.75m, null, StrokeStyle.Dashed));
        bottom.Add(b.Text(0, by + 2.5m, w, 4, "Thank you for your business", 7.5m, align: TextAlign.Center));
        bottom.Add(b.Barcode(7, by + 7.5m, 60, 12, "{{doc.number}}"));
        bottom.Add(b.Qr(25, by + 21, 24, "{{company.name}} {{doc.number}} {{doc.total|money}}"));
        return Make("80 mm receipt", PaperSize.Thermal80, ReportTheme.Compact, new ReportBand(y + 3, top), new ReportSection("s1", "items", head, row, []),
            new ReportBand(by + 47, bottom), ReportBand.Empty(), letterhead: false);
    }

    private static ReportTemplate Voucher()
    {
        var b = new B();
        var top = new List<ReportElement>
        {
            b.Field(0, 1, 190, 8, "doc.title", 15, true, TextAlign.Center, format: FieldFormat.Upper),
            b.Field(0, 10, 190, 5, "doc.status", 10, true, TextAlign.Center, color: "#B42318"),
        };
        top.AddRange(b.Pair(0, 16, 26, 40, "Voucher no.", "doc.number", 9.5m, true));
        top.AddRange(b.Pair(124, 16, 26, 40, "Date", "doc.date", 9.5m));
        top.AddRange(b.Pair(0, 22, 26, 40, "Reference", "doc.reference", 9, false, "doc.reference"));
        top.AddRange(b.Pair(124, 22, 26, 40, "Type", "doc.type", 9));
        top.Add(b.Field(0, 28, 190, 9, "doc.narration", 9, prefix: "Narration: ", showIf: "doc.narration"));
        var (head, row, at) = Columns(b,
            [
                new Col("#", "lines.no", 9), new Col("Code", "lines.code", 22), new Col("Account", "lines.account", 64),
                new Col("Narration", "lines.narration", 47), new Col("Debit", "lines.debit", 24, TextAlign.Right),
                new Col("Credit", "lines.credit", 24, TextAlign.Right),
            ], 8, 7, 8.5m);
        var (dx, dw) = at["lines.debit"];
        var (cx, cw) = at["lines.credit"];
        var bottom = new List<ReportElement>
        {
            b.Line(0, 0.5m, 190, 1),
            b.Text(dx - 40, 2, 39, 5, "Total", 9.5m, true, TextAlign.Right),
            b.Field(dx + 1, 2, dw - 2, 5, "lines.debit", 9.5m, true, TextAlign.Right, Aggregate.Sum),
            b.Field(cx + 1, 2, cw - 2, 5, "lines.credit", 9.5m, true, TextAlign.Right, Aggregate.Sum),
            b.Field(0, 9, 190, 5, "doc.total", 8.5m, format: FieldFormat.Words, prefix: "In words: "),
            b.Line(0, 34, 50), b.Text(0, 35, 50, 4, "Prepared by", 8, align: TextAlign.Center),
            b.Field(0, 29, 50, 4, "doc.enteredBy", 8, align: TextAlign.Center),
            b.Line(70, 34, 50), b.Text(70, 35, 50, 4, "Checked by", 8, align: TextAlign.Center),
            b.Line(140, 34, 50), b.Text(140, 35, 50, 4, "Approved by", 8, align: TextAlign.Center),
        };
        var footer = new ReportBand(6, [b.Field(0, 1, 100, 4, "printed", 7.5m, prefix: "Printed ", color: "#6B7280", dateFormat: "dd-MMM-yyyy HH:mm"), b.PageNumber(110, 1, 80, TextAlign.Right)]);
        return Make("A4 voucher", PaperSize.A4, ReportTheme.Classic, new ReportBand(38, top), new ReportSection("s1", "lines", head, row, []),
            new ReportBand(41, bottom), footer, accent: "#1F2A2A");
    }

    /// <summary>Party ledger, A4: the account and period, entries broken by month with month totals, running balance, closing.</summary>
    private static ReportTemplate Ledger()
    {
        var b = new B();
        var top = new List<ReportElement>
        {
            b.Text(0, 1, 120, 8, "Account statement", 15, true),
            b.Field(0, 10, 120, 6, "account.name", 12, true),
            b.Field(0, 16, 120, 4.5m, "account.code", 8.5m, prefix: "Account ", color: "#6B7280"),
            b.Text(0, 21, 120, 4.5m, "From {{report.from}} to {{report.to}}", 8.5m),
        };
        top.AddRange(b.Pair(130, 11, 30, 30, "Opening", "doc.opening", 9));
        top.AddRange(b.Pair(130, 16, 30, 30, "Closing", "doc.closing", 9, true));
        var (head, row, at) = Columns(b,
            [
                new Col("Date", "entries.date", 22), new Col("Voucher", "entries.voucher", 24), new Col("Narration", "entries.narration", 66),
                new Col("Debit", "entries.debit", 26, TextAlign.Right), new Col("Credit", "entries.credit", 26, TextAlign.Right),
                new Col("Balance", "entries.balance", 26, TextAlign.Right),
            ], 8, 6.5m, 8);
        var (dx, dw) = at["entries.debit"];
        var (cx, cw) = at["entries.credit"];
        var group = new ReportGroup("g1", "entries.date", DatePart.Month,
            new ReportBand(7, [b.Field(1, 1.5m, 80, 4.5m, "entries.date", 8.5m, true, dateFormat: "MMMM yyyy")], Fill: "#F1F5F4"),
            new ReportBand(7,
            [
                b.Text(dx - 50, 1.5m, 49, 4.5m, "Month total", 8, true, TextAlign.Right),
                b.Field(dx + 1, 1.5m, dw - 2, 4.5m, "entries.debit", 8, true, TextAlign.Right, Aggregate.Sum),
                b.Field(cx + 1, 1.5m, cw - 2, 4.5m, "entries.credit", 8, true, TextAlign.Right, Aggregate.Sum),
            ]));
        var bottom = new List<ReportElement>
        {
            b.Line(0, 1, 190, 1),
            b.Text(dx - 50, 3, 49, 5, "Total", 9, true, TextAlign.Right),
            b.Field(dx + 1, 3, dw - 2, 5, "doc.debit", 9, true, TextAlign.Right),
            b.Field(cx + 1, 3, cw - 2, 5, "doc.credit", 9, true, TextAlign.Right),
            b.Text(dx - 50, 9, 49, 5, "Closing balance", 9, true, TextAlign.Right),
            b.Field(cx + 1, 9, 26 + cw - 2, 5, "doc.closing", 10, true, TextAlign.Right),
        };
        var footer = new ReportBand(6, [b.Field(0, 1, 100, 4, "printed", 7.5m, prefix: "Printed ", color: "#6B7280", dateFormat: "dd-MMM-yyyy HH:mm"), b.PageNumber(110, 1, 80, TextAlign.Right)]);
        return Make("A4 statement", PaperSize.A4, ReportTheme.Minimal, new ReportBand(28, top), new ReportSection("s1", "entries", head, row, [group]),
            new ReportBand(16, bottom), footer);
    }

    /// <summary>The letterhead a company starts with: logo, English and Urdu name, contact lines, a rule; contact line at the foot.</summary>
    public static LetterheadDesign Letterhead()
    {
        var b = new B();
        var header = new ReportBand(31,
        [
            b.Logo(0, 0, 26, 24),
            b.Field(30, 0, 105, 9, "company.name", 18, true, color: "#0F4C4C"),
            b.Urdu(130, 0, 60, 12, null, "company.nameUr", 15),
            b.Field(30, 9.5m, 105, 4.5m, "company.tagline", 9, color: "#6B7280"),
            b.Field(30, 14.5m, 160, 4.5m, "company.address", 8.5m),
            b.Text(30, 19, 160, 4.5m, "{{company.phone}}   {{company.email}}   {{company.website}}", 8.5m),
            b.Field(130, 14.5m, 60, 4.5m, "company.ntn", 8.5m, align: TextAlign.Right, prefix: "NTN ", showIf: "company.ntn"),
            b.Line(0, 27, 190, 1.5m, "#0F4C4C"),
        ]);
        var footer = new ReportBand(8,
        [
            b.Line(0, 1, 190, 0.5m, "#9AA19E"),
            b.Text(0, 2.5m, 190, 4, "{{company.address}}  ·  {{company.phone}}  ·  {{company.website}}", 7.5m, align: TextAlign.Center, color: "#6B7280"),
        ]);
        return new LetterheadDesign(ReportRules.CurrentVersion, header, footer, new Watermark(WatermarkKind.None));
    }
}
