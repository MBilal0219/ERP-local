using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Printing;
using EAS.PropertyERP.Modules.Printing.Canvas;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>Module 01d document designer: templates drawn freely, sample data, the renderer (edit and print), barcodes.</summary>
public class CanvasTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    private static readonly PrintLetterhead Company = new("EAS Brass Works", "ای اے ایس", "Since 1990", "Lahore", "042-111", null, "eas.pk", "1234567-8", null,
        "data:image/png;base64,AAAA", null, "Meezan Bank · 0101-123456");

    private static CanvasData Data(CanvasDocType doc, SampleVariant v = SampleVariant.Normal, int seed = 1) => CanvasSamples.Build(doc, v, seed, Company, Today);

    private static CanvasElement Text(string id, decimal x, decimal y, string text, ElementStyle? style = null) =>
        new(id, ElementType.Text, null, x, y, 60, 8, 0, false, false, null, text, style ?? new ElementStyle());

    private static CanvasElement Table(string id, decimal y, decimal h) =>
        new(id, ElementType.Table, null, 0, y, 190, h, 0, false, false, null, null, new ElementStyle(),
            Table: new TableSettings("items", [new("n", "Item", "آئٹم", "{{name}}", 120), new("a", "Amount", null, "{{amount}}", 70, TextAlign.Right, ValueFormat.Money)]));

    private static CanvasTemplate Template(params CanvasElement[] elements) =>
        new(CanvasTemplates.CurrentVersion, CanvasDocType.SaleInvoice, "Blank", CanvasTemplates.Page(PageFormat.A4), elements);

    [Fact]
    public void Every_ready_design_on_every_page_passes_its_checks_and_renders_in_edit_and_print()
    {
        foreach (var s in CanvasStarters.All)
        foreach (var f in Enum.GetValues<PageFormat>())
        {
            var t = CanvasStarters.Build(s.Key, f, width: 120, height: 180);
            Assert.Equal(t, CanvasTemplates.Read(CanvasTemplates.Write(t)) with { Elements = t.Elements }); // round trip
            Assert.Equal(t.Elements.Count, CanvasTemplates.Validate(CanvasTemplates.Read(CanvasTemplates.Write(t))).Elements.Count);
            Assert.All(t.Elements, e => Assert.True(e.X >= 0 && e.Y >= 0 && e.X + e.W <= t.Page.ContentWidth + 0.01m, $"{s.Key} {f} {e.Id} leaves the page"));
            if (!t.Page.Thermal) Assert.All(t.Elements, e => Assert.True(e.Y + e.H <= t.Page.ContentHeight + 0.01m, $"{s.Key} {f} {e.Id} below the page"));
            foreach (var mode in new[] { CanvasRenderMode.Edit, CanvasRenderMode.Print })
                Assert.StartsWith("<!doctype html>", CanvasRenderer.Render(t, Data(t.Doc), mode, "/"));
        }
        Assert.Empty(CanvasStarters.Build("Blank", PageFormat.A4).Elements);
        Assert.Equal(CanvasDocType.Voucher, CanvasStarters.Build("Voucher", PageFormat.A5).Doc);
    }

    [Fact]
    public void Pages_have_their_real_sizes_and_landscape_turns_them()
    {
        Assert.Equal((210m, 297m), (CanvasTemplates.Page(PageFormat.A4).Width, CanvasTemplates.Page(PageFormat.A4).Height));
        Assert.Equal((210m, 148m), (CanvasTemplates.Page(PageFormat.A5, PageOrientation.Landscape).Width, CanvasTemplates.Page(PageFormat.A5, PageOrientation.Landscape).Height));
        Assert.Equal(80m, CanvasTemplates.Page(PageFormat.Thermal80).Width);
        Assert.Equal(58m, CanvasTemplates.Page(PageFormat.Thermal58).Width);
        Assert.True(CanvasTemplates.Page(PageFormat.Thermal58).Thermal);
        Assert.Equal((100m, 150m), (CanvasTemplates.Page(PageFormat.Custom, width: 100, height: 150).Width, CanvasTemplates.Page(PageFormat.Custom, width: 100, height: 150).Height));
    }

    [Fact]
    public void Placeholders_are_filled_and_formatted()
    {
        var d = new CanvasData().Set("doc.total", 1234567.5m).Set("company.name", "eas");
        Assert.Equal("Total 1,234,567.50", CanvasText.Fill("Total {{doc.total|money}}", d));
        Assert.Equal("EAS / ", CanvasText.Fill("{{company.name|upper}} / {{missing}}", d));
        Assert.Contains("Rupees", CanvasText.Fill("{{ doc.total | words }}", d));
        Assert.Equal("7 pcs", CanvasText.Fill("{{qty}} {{unit}}", d, new Dictionary<string, string?> { ["qty"] = "7", ["unit"] = "pcs" }));
        Assert.True(CanvasText.HasPlaceholder("a {{b}}"));
        Assert.False(CanvasText.HasPlaceholder("a {b}"));
    }

    [Fact]
    public void Sample_data_has_normal_long_many_big_and_empty_documents()
    {
        var normal = Data(CanvasDocType.SaleInvoice);
        Assert.Equal("EAS Brass Works", normal.Fields["company.name"]);
        Assert.InRange(normal.Lists["items"].Count, 2, 12);
        Assert.Equal(32, Data(CanvasDocType.SaleInvoice, SampleVariant.ManyRows).Lists["items"].Count);
        Assert.Equal(31, Data(CanvasDocType.Voucher, SampleVariant.ManyRows).Lists["lines"].Count); // 30 + the cash line
        Assert.True(Data(CanvasDocType.SaleInvoice, SampleVariant.LongText).Fields["company.name"]!.Length > normal.Fields["company.name"]!.Length);
        Assert.True(decimal.Parse(Data(CanvasDocType.SaleInvoice, SampleVariant.BigAmounts).Fields["doc.total"]!) > decimal.Parse(normal.Fields["doc.total"]!) * 100);
        Assert.Contains(Data(CanvasDocType.SaleInvoice, SampleVariant.Empty).Fields, f => string.IsNullOrEmpty(f.Value));
        Assert.NotEqual(Data(CanvasDocType.SaleInvoice, seed: 1).Fields["doc.number"], Data(CanvasDocType.SaleInvoice, seed: 2).Fields["doc.number"]);
        Assert.All(CanvasSamples.Fields(CanvasDocType.SaleInvoice).Where(f => f.List is null), f => Assert.True(normal.Fields.ContainsKey(f.Key), f.Key));
    }

    [Fact]
    public void Edit_draws_every_element_where_it_was_placed()
    {
        var urdu = Text("ur", 120, 10, "{{company.nameUr}}", new ElementStyle(Font: CanvasFont.Urdu, Dir: TextDirection.Rtl, Align: TextAlign.Right));
        var hidden = Text("gone", 0, 50, "hidden") with { Hidden = true };
        var html = CanvasRenderer.Render(Template(Text("en", 10, 10, "{{company.name}}") with { Rotation = 15 }, urdu, hidden), Data(CanvasDocType.SaleInvoice), CanvasRenderMode.Edit, "/");
        Assert.Contains("data-id=\"en\"", html);
        Assert.Contains("left:10mm;top:10mm", html);
        Assert.Contains("rotate(15deg)", html);
        Assert.Contains("dir=\"rtl\"", html);
        Assert.Contains("ای اے ایس", html);
        Assert.Contains("Noto Nastaliq Urdu", html);
        Assert.DoesNotContain("data-id=\"gone\"", html);
        Assert.Contains("class=\"cv edit\"", html);
    }

    [Fact]
    public void Print_lets_a_table_grow_and_moves_what_is_under_it_down()
    {
        var t = Template(Text("top", 0, 0, "{{doc.number}}"), Table("tb", 20, 40), Text("total", 120, 70, "{{doc.total|money}}"));
        var html = CanvasRenderer.Render(t, Data(CanvasDocType.SaleInvoice, SampleVariant.ManyRows), CanvasRenderMode.Print, "/");
        var tableAt = html.IndexOf("class=\"flow\"", StringComparison.Ordinal);
        Assert.True(tableAt > html.IndexOf("data-id=\"top\"", StringComparison.Ordinal));
        Assert.True(html.IndexOf("data-id=\"total\"", StringComparison.Ordinal) > tableAt); // the total is in the zone after the table
        Assert.Contains("class=\"zone last\"", html);
        Assert.Contains("min-height:40mm", html);
        Assert.Equal(32, html.Split("<tr>").Length - 2); // every row: 32 + the heading
        Assert.Contains("display: table-header-group", html); // the heading repeats on a new page
        Assert.Contains("آئٹم", CanvasRenderer.Render(t with { Elements = [Table("tb", 20, 40) with { Table = Table("tb", 0, 0).Table! with { ShowHeaderUr = true } }] },
            Data(CanvasDocType.SaleInvoice), CanvasRenderMode.Print, "/"));
    }

    [Fact]
    public void A_page_number_prints_in_the_page_margin()
    {
        var pn = new CanvasElement("pn", ElementType.PageNumber, null, 130, 270, 60, 5, 0, false, false, null, "Page {page} of {pages}",
            new ElementStyle(Align: TextAlign.Right));
        var html = CanvasRenderer.Render(Template(pn), Data(CanvasDocType.SaleInvoice), CanvasRenderMode.Print, "/");
        Assert.Contains("@bottom-right", html);
        Assert.Contains("counter(page)", html);
        Assert.Contains("counter(pages)", html);
    }

    [Fact]
    public void Bad_templates_are_refused_or_clamped()
    {
        static void Refused(CanvasTemplate t) => Assert.Throws<ProblemException>(() => CanvasTemplates.Validate(t));
        Refused(Template(Text("a", 0, 0, "x"), Text("a", 0, 10, "y")));
        Refused(Template(Text("a b", 0, 0, "x")));
        Refused(Template(Text("a", 0, 0, "x", new ElementStyle(Color: "red"))));
        Refused(Template(new CanvasElement("i", ElementType.Image, null, 0, 0, 10, 10, 0, false, false, null, null, null,
            Image: new ImageSettings("data:text/html;base64,PHNjcmlwdD4="))));
        Refused(Template(Table("t", 0, 10) with { Table = Table("t", 0, 10).Table! with { Columns = [] } }));
        Refused(Template(Text("a", 0, 0, new string('x', CanvasTemplates.MaxText + 1))));

        var far = CanvasTemplates.Validate(Template(Text("a", 500, -20, "x") with { W = 900 }));
        var e = far.Elements[0];
        Assert.True(e.X >= 0 && e.Y >= 0 && e.X + e.W <= far.Page.ContentWidth + 0.01m);
        Assert.Equal("#0F4C4C", CanvasTemplates.Validate(Template(Text("a", 0, 0, "x", new ElementStyle(Color: "#0f4c4c")))).Elements[0].Style!.Color);
        Assert.Equal("Blank", CanvasTemplates.Read("not json").Starter);
    }

    [Fact]
    public void Barcodes_are_built_by_the_book()
    {
        Assert.Equal(107, Barcodes.Code128Patterns.Length);
        Assert.All(Barcodes.Code128Patterns.Take(106), p => Assert.Equal(11, p.Sum(c => c - '0')));
        Assert.Equal(13, Barcodes.Code128Patterns[106].Sum(c => c - '0'));
        Assert.Equal(1, Barcodes.EanCheck("400638133393")); // 4006381333931
        Assert.Equal("4006381333931", Barcodes.Ean13Digits("400638133393"));
        Assert.Null(Barcodes.Ean13Digits("12AB"));
        Assert.StartsWith("data:image/svg+xml", Barcodes.Svg("SI-0001", BarcodeFormat.Code128, true, "#000000", "#FFFFFF"));
    }
}
