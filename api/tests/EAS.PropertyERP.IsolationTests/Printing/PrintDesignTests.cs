using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Modules.Printing;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>Module 01d print designer: ready designs, the custom letterhead, watermark, QR, page numbers and the blank letterhead.</summary>
public class PrintDesignTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private static readonly PrintLetterhead Letterhead = new("EAS Brass Works", "ای اے ایس", "Since 1990", "Lahore", "042-111", null, "eas.pk", "1234567-8", null,
        "data:image/png;base64,AAAA", null, "Meezan Bank · 0101-123456");

    private static PrintOptions Options(PaperSize paper = PaperSize.A4, DocumentLayout? layout = null, int copies = 1) =>
        new(paper, "Sales invoice", true, true, null, "Thank you", ["Received by"], copies, layout);

    private static PrintPage Page(bool blank = false) =>
        new("SI-0001", null, o => PrintDocuments.Invoice(PrintService.SampleInvoice(new FixedClock()), o), "EAS Brass Works\nSales invoice SI-0001", blank);

    private sealed class FixedClock : IClock { public DateTimeOffset UtcNow => At; }

    private static string Render(PrintOptions o, PrintDesign? d = null, bool blank = false) => PrintLayout.Render(Letterhead, o, Page(blank), "/", At, d);

    [Fact]
    public void Ready_designs_pass_their_own_checks_and_round_trip()
    {
        foreach (var preset in PrintDesigns.Presets)
        {
            var d = PrintDesigns.Preset(preset);
            Assert.Equal(preset, PrintDesigns.Validate(d).Preset);
            var back = PrintDesigns.Read(PrintDesigns.Write(d));
            Assert.Equal(d.Color, back.Color);
            Assert.Equal(d.Elements.Count, back.Elements.Count);
        }
        Assert.Equal(DesignPreset.Classic, PrintDesigns.Read(null).Preset);
        Assert.Equal(DesignPreset.Classic, PrintDesigns.Read("{not json").Preset);
    }

    [Fact]
    public void Bad_designs_are_refused()
    {
        var d = PrintDesigns.Default;
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Color = "teal" }));
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { UrduSize = 60 }));
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Thermal = d.Thermal with { LogoMm = 50 } }));
        var outside = d.Elements[0] with { X = 180, W = 30 };
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Elements = [outside] }));
        var twice = d.Elements[0];
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Elements = [twice, twice] }));
        var empty = new HeaderElement("t", HeaderElementKind.Text, 0, 0, 20, 5, 10, ElementAlign.Left, false, false, " ");
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Elements = [empty] }));
        Assert.Equal("#ABCDEF", PrintDesigns.Validate(d with { Color = "#abcdef" }).Color);
    }

    [Fact]
    public void Design_sets_colour_preset_table_and_sizes()
    {
        var modern = PrintDesigns.Preset(DesignPreset.Modern) with { Color = "#123456", NameSize = 30 };
        var html = Render(Options(), modern);
        Assert.Contains("--accent: #123456", html);
        Assert.Contains("sheet p-modern t-zebra", html);
        Assert.Contains("font-size: 30px", html);
        Assert.Contains("lh lh-auto", html);
    }

    [Fact]
    public void Custom_letterhead_places_elements_and_scales_to_a5()
    {
        var custom = PrintDesigns.Preset(DesignPreset.Classic) with { Header = HeaderMode.Custom };
        var a4 = Render(Options(), custom);
        Assert.Contains("lh lh-free line", a4);
        Assert.Contains("zoom:1\"", a4);
        Assert.Contains("class=\"el k-name accent\" data-el=\"name\" style=\"left:34mm;top:1mm;width:100mm;height:9mm;font-size:19px;font-weight:700;", a4);
        Assert.Contains("ای اے ایس", a4);
        var a5 = Render(Options(PaperSize.A5), custom);
        Assert.Contains("zoom:0.6947", a5);   // (148 - 2 × 8) / 190
        // thermal rolls keep their own compact letterhead
        Assert.Contains("lh lh-auto", Render(Options(PaperSize.Thermal80), custom));
        // Urdu switched off: the Urdu element is left out
        Assert.DoesNotContain("k-nameur", Render(Options() with { ShowUrdu = false }, custom));
    }

    [Fact]
    public void Watermark_prints_once_and_shows_on_each_sheet_but_never_on_a_roll()
    {
        var layout = DocumentLayout.Default with { Watermark = new WatermarkSetting(WatermarkKind.Text, "PAID", 10, 50, -30) };
        var html = Render(Options(layout: layout, copies: 2));
        Assert.Equal(1, html.Split("wm wm-print").Length - 1);
        Assert.Equal(2, html.Split("wm wm-screen").Length - 1);
        Assert.Contains("opacity:0.10;transform:translate(-50%,-50%) rotate(-30deg)\">PAID", html);
        Assert.DoesNotContain("wm-print\">", Render(Options(PaperSize.Thermal80, layout)));
        var logo = layout with { Watermark = layout.Watermark with { Kind = WatermarkKind.Logo } };
        Assert.Contains("<img src=\"data:image/png;base64,AAAA\" alt=\"\" style=\"width:95mm;", Render(Options(layout: logo)));
        Assert.Throws<ProblemException>(() => DocumentLayout.Validate(layout with { Watermark = layout.Watermark with { Opacity = 90 } }));
    }

    [Fact]
    public void Layout_switches_margins_page_numbers_qr_stamp_and_bank()
    {
        var layout = DocumentLayout.Default with
        {
            Margins = MarginSize.Large, PageNumbers = true, Qr = true, StampBox = true, BankDetails = true, AmountInWords = false, ShowSku = false, PreviousBalance = false,
        };
        var html = Render(Options(layout: layout));
        Assert.Contains("@page { size: A4; margin: 16mm 16mm 16mm; @bottom-right { content: \"Page \" counter(page) \" of \" counter(pages);", html);
        Assert.Contains("class=\"qr\" src=\"data:image/svg+xml;base64,", html);
        Assert.Contains("Company stamp", html);
        Assert.Contains("Meezan Bank", html);
        Assert.DoesNotContain("Rupees thirty-seven", html);
        Assert.DoesNotContain("BR-HNG-01", html);
        Assert.DoesNotContain("Previous balance", html);

        var plain = Render(Options());
        Assert.Contains("@page { size: A4; margin: 10mm; }", plain);
        Assert.DoesNotContain("class=\"qr\"", plain);
        Assert.DoesNotContain("Meezan Bank", plain);
        Assert.Contains("BR-HNG-01", plain);
        Assert.Contains("Previous balance", plain);
    }

    [Fact]
    public void Blank_letterhead_has_no_document()
    {
        var html = Render(Options(copies: 3), blank: true);
        Assert.Equal(1, html.Split("<section class=\"copy\">").Length - 1);
        Assert.Contains("EAS Brass Works", html);
        Assert.DoesNotContain("Al-Madina Hardware", html);
        Assert.DoesNotContain("class=\"doc-title\"", html);
        Assert.Contains("Thank you", html);
    }

    [Fact]
    public void Body_parts_are_marked_and_styled_by_the_design()
    {
        var plain = Render(Options());
        foreach (var key in new[] { "lh", "head", "facts", "parties", "lines", "summary", "words", "end", "foot" })
            Assert.Contains($"data-block=\"{key}\"", plain);
        Assert.DoesNotContain(".body { display: flex", plain); // nothing moved: the body flows as before

        var d = PrintDesigns.Default with
        {
            Blocks = [new BlockStyle("parties", false, 100, 1), new BlockStyle("terms", true, 100, 18), new BlockStyle("lines", true, 130, 8)],
        };
        var styled = Render(Options(), PrintDesigns.Validate(d));
        Assert.Contains(".body { display: flex; flex-direction: column; }", styled);
        Assert.Contains(".body > [data-block=\"parties\"] { order: 1; }", styled);
        Assert.Contains("[data-block=\"terms\"] { display: none; }", styled);
        Assert.Contains("[data-block=\"lines\"] { font-size: 130%; }", styled); // the table is never hidden

        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Blocks = [new BlockStyle("nope", false, 100, 0)] }));
        Assert.Throws<ProblemException>(() => PrintDesigns.Validate(d with { Blocks = [new BlockStyle("facts", false, 300, 0)] }));
    }

    [Fact]
    public void Blank_template_starts_empty_and_custom_elements_are_marked()
    {
        var blank = PrintDesigns.Preset(DesignPreset.Blank);
        Assert.Equal((HeaderMode.Custom, 0), (blank.Header, blank.Elements.Count));
        var name = new HeaderElement("n1", HeaderElementKind.Name, 0, 0, 120, 10, 22, ElementAlign.Left, true, true, null);
        var html = Render(Options(), PrintDesigns.Validate(blank with { Elements = [name] }));
        Assert.Contains("data-el=\"n1\"", html);
        Assert.Contains("EAS Brass Works", html);
    }
}
