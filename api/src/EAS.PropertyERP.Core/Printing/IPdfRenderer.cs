namespace EAS.PropertyERP.Core.Printing;

/// <summary>
/// Turns a printed document's HTML into a PDF (module 01d): headless Chromium, so Urdu (Nastaliq) and the layout come
/// out exactly as on screen. The HTML may only use the print assets (fonts) and inline data; nothing else is fetched.
/// </summary>
public interface IPdfRenderer
{
    /// <summary>Base address the HTML uses for its fonts; the renderer answers these itself.</summary>
    const string AssetBase = "https://print.assets/";

    Task<byte[]> RenderAsync(string html, PaperSize paper, CancellationToken ct = default);

    /// <summary>
    /// A designed document (the document designer): its own sheet size from the page's CSS, or for a roll
    /// (<paramref name="heightMm"/> null) as long as its <c>.paper</c> is, at <paramref name="widthMm"/>.
    /// </summary>
    Task<byte[]> RenderSheetAsync(string html, decimal widthMm, decimal? heightMm, CancellationToken ct = default);
}
