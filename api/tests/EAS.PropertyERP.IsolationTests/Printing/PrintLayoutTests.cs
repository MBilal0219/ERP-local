using System.Text;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Infrastructure.Printing;
using EAS.PropertyERP.Modules.Printing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>Module 01d: the shared print layout and the PDF renderer, without a database.</summary>
public class PrintLayoutTests
{
    private sealed class FixedClock : IClock { public DateTimeOffset UtcNow => new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero); }

    private static readonly PrintLetterhead Letterhead = new("EAS <Brass> Works", "ای اے ایس", "Since 1990", "Lahore", "042-111", null, null, "1234567-8", null, null, null);

    private static PrintOptions Options(PaperSize paper, int copies = 1) =>
        new(paper, "Sales invoice", true, true, "Goods once sold are not returned.", "Thank you", ["Received by", "Authorised signature"], copies);

    private static string Invoice(PaperSize paper, int copies = 1) =>
        PrintLayout.Render(Letterhead, Options(paper, copies), new PrintPage("SI-0001", "Draft", o => PrintDocuments.Invoice(PrintService.SampleInvoice(new FixedClock()), o)),
            "/", new FixedClock().UtcNow);

    [Fact]
    public void Invoice_shows_letterhead_lines_totals_and_urdu_escaped()
    {
        var html = Invoice(PaperSize.A4);
        Assert.Contains("EAS &lt;Brass&gt; Works", html);
        Assert.DoesNotContain("<Brass>", html);
        Assert.Contains("SI-0001", html);
        Assert.Contains("Al-Madina Hardware", html);
        Assert.Contains("پیتل دروازے کا ہینڈل", html);
        Assert.Contains("20,400.00", html);
        Assert.Contains("37,700.00", html);
        Assert.Contains("NTN 1234567-8", html);
        Assert.Contains("@page { size: A4; margin: 10mm; }", html);
        Assert.Contains("Rupees thirty-seven thousand seven hundred only", html);
        Assert.Contains(">Draft<", html);
    }

    [Fact]
    public void Copies_repeat_the_page_with_their_names()
    {
        var html = Invoice(PaperSize.A5, 3);
        Assert.Equal(3, html.Split("<section class=\"copy\">").Length - 1);
        Assert.Contains("Customer copy", html);
        Assert.Contains("Store copy", html);
    }

    [Fact]
    public void Thermal_is_a_compact_roll()
    {
        var html = Invoice(PaperSize.Thermal80);
        Assert.Contains("class=\"thermal\"", html);
        Assert.Contains("@page { size: 80mm 297mm; margin: 0; }", html);
    }

    [Fact]
    public void Settings_are_checked()
    {
        var ok = PrintSettingsService.Validate(PrintDocumentKind.SaleInvoice,
            new SavePrintSettingCommand(PaperSize.A5, "  ", true, false, null, null, [" A ", "", "B|C"], 2));
        Assert.Equal("Sales invoice", ok.Title);
        Assert.Equal(["A", "B/C"], ok.Signatures);
        Assert.Throws<ProblemException>(() => PrintSettingsService.Validate(PrintDocumentKind.Voucher,
            new SavePrintSettingCommand(PaperSize.A4, null, true, true, null, null, null, 4)));
        Assert.Throws<ProblemException>(() => PrintSettingsService.Validate(PrintDocumentKind.Voucher,
            new SavePrintSettingCommand((PaperSize)9, null, true, true, null, null, null, 1)));
        Assert.Throws<ProblemException>(() => PrintSettingsService.Validate(PrintDocumentKind.Voucher,
            new SavePrintSettingCommand(PaperSize.A4, null, true, true, null, null, ["1", "2", "3", "4", "5"], 1)));
    }

    [Theory]
    [InlineData(PaperSize.A4)]
    [InlineData(PaperSize.Thermal80)]
    public async Task Pdf_renders_with_headless_chrome(PaperSize paper)
    {
        var chrome = new[] { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            "/usr/bin/chromium", "/usr/bin/google-chrome" }.FirstOrDefault(File.Exists);
        if (chrome is null) return;   // no browser on this machine: nothing to check
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Print:ChromePath"] = chrome }).Build();
        // The app serves the font from wwwroot/fonts (copied there from frontend/public by the Angular build).
        var root = Directory.CreateTempSubdirectory("print-");
        Directory.CreateDirectory(Path.Combine(root.FullName, "wwwroot", "fonts"));
        File.Copy(Path.Combine(RepoRoot(), "frontend", "public", "fonts", "NotoNastaliqUrdu.ttf"), Path.Combine(root.FullName, "wwwroot", "fonts", "NotoNastaliqUrdu.ttf"));
        await using var renderer = new ChromiumPdfRenderer(config, new HostingEnvironment { ContentRootPath = root.FullName },
            NullLogger<ChromiumPdfRenderer>.Instance);
        var html = PrintLayout.Render(Letterhead, Options(paper), new PrintPage("SI-0001", null, o => PrintDocuments.Invoice(PrintService.SampleInvoice(new FixedClock()), o)),
            IPdfRenderer.AssetBase, new FixedClock().UtcNow);
        var bytes = await renderer.RenderAsync(html, paper, CancellationToken.None);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 5_000);
        Assert.Contains("NotoNastaliqUrdu", Encoding.Latin1.GetString(bytes));   // the Urdu names drawn in the Urdu font
        root.Delete(true);
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "frontend", "public"))) return dir.FullName;
        throw new DirectoryNotFoundException("The repository root (with frontend/public) was not found.");
    }
}
