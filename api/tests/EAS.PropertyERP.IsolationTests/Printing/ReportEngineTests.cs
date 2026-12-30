using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Modules.Printing;
using EAS.PropertyERP.Modules.Printing.Reports;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>Module 01d report designer: ready reports, fitting to a paper, the checks, the band engine, totals, groups and formats.</summary>
public class ReportEngineTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private static readonly PrintLetterhead Company = new("EAS Brass Works", "ای اے ایس", "Since 1990", "Lahore", "042-111", null, "eas.pk", "1234567-8", null,
        "data:image/png;base64,AAAA", null, null, "Meezan Bank · 0101-123456");

    private static ReportData Sample(string source, SampleSize size = SampleSize.Normal) =>
        ReportSources.Sample(source, ReportSources.Start(Company, new DateTime(2026, 12, 20, 10, 30, 0), "Bilal"), Today, size);

    private static string Render(ReportTemplate t, string source, ReportData? data = null, LetterheadDesign? lh = null) =>
        ReportRenderer.Render(t, ReportSources.Get(source)!, data ?? Sample(source), lh, "/");

    private static ReportElement Field(string id, string field, Aggregate agg = Aggregate.None, decimal x = 0) =>
        new(id, ElementKind.Field, x, 0, 40, 5, Field: field, Aggregate: agg);

    private static ReportTemplate Blank(string source, ReportBand? top = null, ReportSection? section = null, ReportBand? bottom = null) =>
        ReportStarters.Blank(source, PaperSize.A4, PageOrientation.Portrait) with
        {
            Id = "t1", Top = top ?? ReportBand.Empty(10), Bottom = bottom ?? ReportBand.Empty(),
            Sections = section is null ? [] : [section],
        };

    [Fact]
    public void Every_default_report_and_every_paper_passes_its_checks_and_renders()
    {
        foreach (var (source, _) in ReportStarters.Defaults)
        {
            var pack = ReportStarters.Pack(source);
            Assert.Single(pack.Templates, t => t.IsDefault);
            Assert.All(pack.Templates, t => Assert.False(t.IsEmpty));
            foreach (var t in pack.Templates) Assert.Contains("</html>", Render(t, source, Sample(source, SampleSize.ManyRows), ReportStarters.Letterhead()));
            foreach (var paper in Enum.GetValues<PaperSize>())
            foreach (var blank in new[] { false, true })
            {
                var t = ReportStarters.Template(source, paper, PageOrientation.Landscape, blank);
                var checkedPack = ReportRules.Validate(new ReportPack(1, source, [t], []));
                Assert.Equal(paper, checkedPack.Templates[0].Paper);
                Assert.Equal(t.Thermal ? PageOrientation.Portrait : PageOrientation.Landscape, checkedPack.Templates[0].Orientation);
            }
        }
        // The letterhead's own checks.
        Assert.Equal(ReportStarters.Letterhead().Header.Elements.Count, ReportRules.ValidateLetterhead(ReportStarters.Letterhead()).Header.Elements.Count);
    }

    [Fact]
    public void A_design_fitted_to_another_paper_scales_to_the_new_width_and_a_roll_gets_the_compact_look()
    {
        var a4 = ReportStarters.Pack(ReportSources.SaleInvoice).Templates[0];
        var a5 = ReportStarters.Fit(a4, PaperSize.A5, PageOrientation.Portrait);
        var k = (148m - 16) / 190;
        var e4 = a4.Top.Elements.First(e => e.Field == "customer.name");
        var e5 = a5.Top.Elements.First(e => e.Field == "customer.name");
        Assert.Equal(Math.Round(e4.W * k, 2), e5.W);
        Assert.Equal(Math.Round(a4.Top.Height * k, 2), a5.Top.Height);
        Assert.True(e5.Size < e4.Size);
        var roll = ReportStarters.Fit(a4, PaperSize.Thermal58, PageOrientation.Landscape);
        Assert.Equal((ReportTheme.Compact, false, PageOrientation.Portrait), (roll.Theme, roll.Letterhead, roll.Orientation));
        Assert.All(roll.Bands().SelectMany(b => b.Elements), e => Assert.True(e.Size is null || e.Size >= 6));
    }

    [Fact]
    public void The_checks_refuse_what_the_data_does_not_have_and_keep_one_printable_default()
    {
        var src = ReportSources.Voucher;
        ReportPack Pack(params ReportTemplate[] t) => new(1, src, t, []);
        var bad = Blank(src, new ReportBand(10, [Field("f1", "customer.name")]));
        Assert.Contains("customer.name", Assert.Throws<ProblemException>(() => ReportRules.Validate(Pack(bad))).Message);
        var text = Blank(src, new ReportBand(10, [new ReportElement("x", ElementKind.Text, 0, 0, 20, 5, Text: "{{doc.nope}}")]));
        Assert.Throws<ProblemException>(() => ReportRules.Validate(Pack(text)));
        var twice = Blank(src, new ReportBand(10, [Field("a", "doc.number"), Field("a", "doc.date")]));
        Assert.Contains("share the id", Assert.Throws<ProblemException>(() => ReportRules.Validate(Pack(twice))).Message);
        var colour = Blank(src, new ReportBand(10, [new ReportElement("x", ElementKind.Box, 0, 0, 20, 5, Fill: "red")]));
        Assert.Throws<ProblemException>(() => ReportRules.Validate(Pack(colour)));
        var group = Blank(src, section: new ReportSection("s", "lines", ReportBand.Empty(5), ReportBand.Empty(5),
            [new ReportGroup("g", "doc.date", DatePart.Month, ReportBand.Empty(), ReportBand.Empty())]));
        Assert.Throws<ProblemException>(() => ReportRules.Validate(Pack(group)));
        Assert.Throws<ProblemException>(() => ReportRules.Validate(Pack(Enumerable.Range(0, 9).Select(i => Blank(src) with { Id = $"t{i}" }).ToArray())));
        Assert.Throws<ProblemException>(() => ReportRules.Validate(new ReportPack(1, "nope", [Blank(src)], [])));

        // Off the page: clamped. Unknown date format: the software's. A total in a row: none. Values asked when printing: allowed.
        var odd = Blank(src, new ReportBand(5,
        [
            new ReportElement("x", ElementKind.Field, 500, 3, 999, 5, Field: "doc.date", DateFormat: "yy/dd/MM", Aggregate: Aggregate.Sum),
            new ReportElement("y", ElementKind.Text, 0, 0, 20, 5, Text: "Gate {{ask.gate}}"),
        ]));
        var ok = ReportRules.Validate(new ReportPack(1, src, [odd], [new ReportPrompt("gate", "Gate pass no.")])).Templates[0].Top;
        Assert.Equal((0m, 190m, (string?)null, Aggregate.None), (ok.Elements[0].X, ok.Elements[0].W, ok.Elements[0].DateFormat, ok.Elements[0].Aggregate));
        Assert.Equal(8, ok.Height);   // the band grows to hold what is on it

        // The default: an empty or switched-off template never is; the next one that prints takes over.
        var pack = ReportRules.Validate(Pack(Blank(src) with { Id = "e", IsDefault = true, Top = ReportBand.Empty() },
            ReportStarters.Template(src, PaperSize.A5, PageOrientation.Portrait, false) with { Id = "off", Active = false },
            ReportStarters.Template(src, PaperSize.A4, PageOrientation.Portrait, false) with { Id = "on" }));
        Assert.Equal("on", pack.Templates.Single(t => t.IsDefault).Id);
    }

    [Fact]
    public void Every_sale_invoice_paper_prints_the_bill_number_as_a_barcode_and_a_qr()
    {
        foreach (var t in ReportStarters.Pack(ReportSources.SaleInvoice).Templates)
        {
            var html = Render(t, ReportSources.SaleInvoice, Sample(ReportSources.SaleInvoice, SampleSize.Normal), ReportStarters.Letterhead());
            Assert.True(Regex.Matches(html, "data:image/svg").Count >= 2, t.Name);
        }
    }

    [Fact]
    public void The_invoice_prints_its_rows_in_the_table_head_frame_with_urdu_totals_words_letterhead_and_page_numbers()
    {
        var pack = ReportStarters.Pack(ReportSources.SaleInvoice);
        var lh = ReportStarters.Letterhead() with { Watermark = new Watermark(WatermarkKind.Text, "PAID", 10, 50, -30) };
        // The A4 invoice draws its own company header; switched on, the letterhead and its watermark print too.
        var html = Render(pack.Templates[0] with { Letterhead = true }, ReportSources.SaleInvoice, Sample(ReportSources.SaleInvoice, SampleSize.ManyRows), lh);
        Assert.Equal(40, Regex.Matches(html, "<tr class=\"r\"><td><div class=\"band b-row").Count);
        Assert.Contains("<thead><tr><td><div class=\"band b-head", html);
        Assert.Contains("پیتل قبضہ", html);
        Assert.Contains("EAS Brass Works", html);                    // the letterhead's company name
        Assert.Contains(">PAID</div>", html);                        // the watermark
        Assert.Contains("@bottom-right { content: \"Page \" counter(page) \" of \" counter(pages)", html);
        Assert.Contains("class=\"pf\"", html);                       // footer on every page
        Assert.Contains("Rupees", html);
        Assert.Contains("Printed 20-Dec-2026 10:30", html);

        // On a roll: no letterhead, no watermark, no page frame.
        var roll = Render(pack.Templates.Single(t => t.Paper == PaperSize.Thermal80), ReportSources.SaleInvoice, null, lh);
        Assert.DoesNotContain(">PAID<", roll);
        Assert.DoesNotContain("class=\"frame\"", roll);
        Assert.Contains("body class=\"rp th-compact thermal\"", roll);
    }

    [Fact]
    public void Groups_break_the_ledger_by_month_with_their_own_totals_and_a_running_total_keeps_counting()
    {
        var src = ReportSources.PartyLedger;
        var data = new ReportData();
        DateOnly D(int m, int d) => new(2026, m, d);
        data.Lists["entries"] =
        [
            ReportData.Row(("date", D(10, 5)), ("debit", 100m), ("credit", 0m)),
            ReportData.Row(("date", D(11, 2)), ("debit", 0m), ("credit", 30m)),
            ReportData.Row(("date", D(10, 20)), ("debit", 50m), ("credit", 0m)),
            ReportData.Row(("date", D(11, 9)), ("debit", 5m), ("credit", 0m)),
        ];
        var head = new ReportBand(5, [new ReportElement("gh", ElementKind.Field, 0, 0, 50, 5, Field: "entries.date", DateFormat: "MMMM yyyy")]);
        var foot = new ReportBand(5, [Field("gd", "entries.debit", Aggregate.Sum), Field("gc", "entries.credit", Aggregate.Count, 50)]);
        var row = new ReportBand(5, [Field("rd", "entries.debit"), new ReportElement("run", ElementKind.Field, 50, 0, 40, 5, Field: "entries.debit", Aggregate: Aggregate.Running, Prefix: "R:")]);
        var t = Blank(src, section: new ReportSection("s", "entries", ReportBand.Empty(5), row, [new ReportGroup("g", "entries.date", DatePart.Month, head, foot)]),
            bottom: new ReportBand(5, [Field("all", "entries.debit", Aggregate.Sum), Field("avg", "entries.debit", Aggregate.Avg, 50)]));
        t = ReportRules.Validate(new ReportPack(1, src, [t], [])).Templates[0];
        var html = Render(t, src, data);
        var words = Regex.Matches(html[html.IndexOf("<body", StringComparison.Ordinal)..], ">([^<]+)<").Select(m => m.Groups[1].Value).ToArray();
        // October (its 2 rows in their own order), then November; each month with its totals; the grand totals last.
        Assert.Equal(["October 2026", "100.00", "R:100.00", "50.00", "R:150.00", "150.00", "2",
            "November 2026", "0.00", "R:150.00", "5.00", "R:155.00", "5.00", "2", "155.00", "38.75"], words);
    }

    [Fact]
    public void Show_if_prefixes_blank_zero_and_prompts_fill_only_what_has_a_value()
    {
        var src = ReportSources.SaleInvoice;
        var data = Sample(src).Set("doc.reference", null).Set("doc.freight", 0m).Set("ask.gate", "G-77");
        var t = ReportRules.Validate(new ReportPack(1, src, [Blank(src, new ReportBand(20,
        [
            new ReportElement("a", ElementKind.Text, 0, 0, 40, 5, Text: "Ref label", ShowIf: "doc.reference"),
            new ReportElement("b", ElementKind.Field, 0, 5, 40, 5, Field: "customer.phone", Prefix: "Ph: ", Suffix: " (mobile)"),
            new ReportElement("c", ElementKind.Field, 0, 10, 40, 5, Field: "doc.freight", BlankZero: true, Prefix: "Freight "),
            new ReportElement("d", ElementKind.Text, 0, 15, 40, 5, Text: "Gate {{ask.gate}}, total {{doc.total|money}}"),
            new ReportElement("e", ElementKind.Field, 40, 0, 40, 5, Field: "items.amount", Aggregate: Aggregate.Max, Decimals: 0),
        ]))], [new ReportPrompt("gate", "Gate pass")])).Templates[0];
        var html = Render(t, src, data);
        Assert.DoesNotContain("Ref label", html);
        Assert.Contains("Ph: 0300-1234567 (mobile)", html);
        Assert.DoesNotContain("Freight ", html);
        Assert.Matches(@"Gate G-77, total [\d,]+\.\d\d", html);
        Assert.Contains(">16,720<", html);   // the biggest line (44 x 380), no decimals
    }

    [Theory]
    [InlineData("dd-MMM-yyyy", "05-Mar-2026")]
    [InlineData("dd/MM/yyyy", "05/03/2026")]
    [InlineData("MMMM dd, yyyy", "March 05, 2026")]
    [InlineData("dddd, dd MMMM yyyy", "Thursday, 05 March 2026")]
    [InlineData(null, "05-Mar-2026")]
    [InlineData("not a format", "05-Mar-2026")]
    public void Dates_print_in_the_software_format_or_the_one_chosen(string? format, string expected) =>
        Assert.Equal(expected, ReportFormat.Value(new DateOnly(2026, 3, 5), FieldType.Date, FieldFormat.Auto, format, null, false));

    [Fact]
    public void Numbers_print_as_money_quantity_words_with_the_decimals_chosen()
    {
        string V(object v, FieldType t, FieldFormat f = FieldFormat.Auto, int? d = null, bool blank = false) => ReportFormat.Value(v, t, f, null, d, blank);
        Assert.Equal("1,250.50", V(1250.5m, FieldType.Money));
        Assert.Equal("1,251", V(1250.5m, FieldType.Money, d: 0));
        Assert.Equal("12.125", V(12.125m, FieldType.Qty));
        Assert.Equal("Rupees one thousand two hundred fifty only", V(1250m, FieldType.Money, FieldFormat.Words));
        Assert.Equal("", V(0m, FieldType.Money, blank: true));
        Assert.Equal("AL-MADINA", V("Al-Madina", FieldType.Text, FieldFormat.Upper));
    }
}
