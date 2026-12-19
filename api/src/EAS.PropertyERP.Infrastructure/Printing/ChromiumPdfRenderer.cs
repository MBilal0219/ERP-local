using EAS.PropertyERP.Core.Printing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PuppeteerSharp;
using PuppeteerSharp.Media;

namespace EAS.PropertyERP.Infrastructure.Printing;

/// <summary>
/// Turns a printed document's HTML into a PDF with headless Chrome (module 01d). One browser for the whole app, a few pages at a
/// time. The page runs no script and reaches no network: the Urdu font is served from the app's own copy and every other
/// request is refused (the logo is inline). A thermal roll's PDF is as long as its content.
/// </summary>
public sealed class ChromiumPdfRenderer(IConfiguration config, IHostEnvironment env, ILogger<ChromiumPdfRenderer> log) : IPdfRenderer, IAsyncDisposable
{
    private const int MaxPages = 3;
    private readonly SemaphoreSlim _pages = new(MaxPages, MaxPages);
    private readonly SemaphoreSlim _launch = new(1, 1);
    private IBrowser? _browser;
    private byte[]? _font;

    public Task<byte[]> RenderAsync(string html, PaperSize paper, CancellationToken ct)
    {
        var thermal = paper is PaperSize.Thermal80 or PaperSize.Thermal58;
        return RenderCoreAsync(html, thermal ? (paper == PaperSize.Thermal58 ? 58 : 80) : null,
            "Math.max(1, ...Array.from(document.querySelectorAll('.copy'), e => e.getBoundingClientRect().height))", ct);
    }

    public Task<byte[]> RenderSheetAsync(string html, decimal widthMm, decimal? heightMm, CancellationToken ct) =>
        RenderCoreAsync(html, heightMm is null ? (double)widthMm : null,
            "Math.max(1, ...Array.from(document.querySelectorAll('.paper'), e => e.getBoundingClientRect().height))", ct);

    /// <param name="rollWidthMm">A roll: laid out at this width and cut as long as <paramref name="measure"/> says; null = the CSS page size.</param>
    private async Task<byte[]> RenderCoreAsync(string html, double? rollWidthMm, string measure, CancellationToken ct)
    {
        await _pages.WaitAsync(ct);
        try
        {
            var browser = await BrowserAsync(ct);
            await using var page = await browser.NewPageAsync();
            var thermal = rollWidthMm is not null;
            var widthMm = rollWidthMm ?? 0;
            // A roll is laid out at its own width, so its length can be measured.
            if (thermal) await page.SetViewportAsync(new ViewPortOptions { Width = (int)Math.Round(widthMm * 96 / 25.4), Height = 1000 });
            await page.SetJavaScriptEnabledAsync(false);
            await page.SetRequestInterceptionAsync(true);
            page.Request += async (_, e) =>
            {
                if (e.Request.Url == IPdfRenderer.AssetBase + "fonts/NotoNastaliqUrdu.ttf" && Font() is { } font)
                    // The page (about:blank) is another origin: a web font needs CORS to be used.
                    await e.Request.RespondAsync(new ResponseData
                    {
                        Status = System.Net.HttpStatusCode.OK, ContentType = "font/ttf", BodyData = font,
                        Headers = new Dictionary<string, object> { ["Access-Control-Allow-Origin"] = "*" },
                    });
                else if (e.Request.Url.StartsWith("data:", StringComparison.Ordinal))
                    await e.Request.ContinueAsync();
                else
                    await e.Request.AbortAsync();
            };
            await page.SetContentAsync(html, new SetContentOptions { WaitUntil = [WaitUntilNavigation.Load], Timeout = 30_000 });
            await page.EmulateMediaTypeAsync(MediaType.Print);
            // Script stays off for the document; the renderer turns it on only to wait for the fonts (the Urdu one) and to measure.
            await page.SetJavaScriptEnabledAsync(true);
            await page.EvaluateExpressionAsync<bool>("document.fonts.ready.then(() => true)");

            var options = new PdfOptions { PrintBackground = true, PreferCSSPageSize = !thermal };
            if (thermal)
            {
                // Each copy is one page of the roll, as long as the longest copy.
                var heightPx = await page.EvaluateExpressionAsync<double>(measure);
                options.Width = $"{widthMm.ToString(System.Globalization.CultureInfo.InvariantCulture)}mm";
                options.Height = $"{Math.Ceiling(heightPx * 25.4 / 96) + 4}mm";
                options.MarginOptions = new MarginOptions { Top = "0", Bottom = "0", Left = "0", Right = "0" };
            }
            return await page.PdfDataAsync(options);
        }
        finally
        {
            _pages.Release();
        }
    }

    private async Task<IBrowser> BrowserAsync(CancellationToken ct)
    {
        if (_browser is { IsConnected: true }) return _browser;
        await _launch.WaitAsync(ct);
        try
        {
            if (_browser is { IsConnected: true }) return _browser;
            if (_browser is not null) await _browser.DisposeAsync();
            var path = ExecutablePath();
            if (path is null)
            {
                log.LogInformation("No Chrome found for PDF printing; downloading Chromium.");
                path = (await new BrowserFetcher().DownloadAsync()).GetExecutablePath();
            }
            _browser = await Puppeteer.LaunchAsync(new LaunchOptions
            {
                Headless = true,
                ExecutablePath = path,
                Args = ["--disable-gpu", "--no-first-run", "--disable-extensions", "--disable-dev-shm-usage", "--font-render-hinting=none"],
            });
            return _browser;
        }
        finally
        {
            _launch.Release();
        }
    }

    /// <summary>Print:ChromePath, else Chrome or Edge on Windows, Chromium or Chrome on Linux; null = download one.</summary>
    private string? ExecutablePath()
    {
        var configured = config["Print:ChromePath"];
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        string[] known = OperatingSystem.IsWindows()
            ? [@"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
               @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"]
            : ["/usr/bin/chromium", "/usr/bin/chromium-browser", "/usr/bin/google-chrome", "/usr/bin/google-chrome-stable", "/snap/bin/chromium"];
        return known.FirstOrDefault(File.Exists);
    }

    private byte[]? Font()
    {
        if (_font is not null) return _font;
        var file = Path.Combine(env.ContentRootPath, "wwwroot", "fonts", "NotoNastaliqUrdu.ttf");
        return _font = File.Exists(file) ? File.ReadAllBytes(file) : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null) await _browser.DisposeAsync();
    }
}
