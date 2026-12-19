using System.Globalization;
using System.Text;
using EAS.PropertyERP.Core.Printing;
using QRCoder;
using static EAS.PropertyERP.Modules.Printing.PrintFormat;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>The letterhead as printed: the company's details, resolved (name falls back to the company's name).</summary>
public sealed record PrintLetterhead(
    string Name, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website, string? Ntn, string? Strn,
    string? LogoDataUrl, string? BranchLine, string? BankDetails = null);

/// <summary>How one document prints, resolved from its settings row (or the defaults).</summary>
public sealed record PrintOptions(
    PaperSize Paper, string Title, bool ShowLogo, bool ShowUrdu, string? Terms, string? Footer, IReadOnlyList<string> Signatures, int Copies,
    DocumentLayout? Layout = null)
{
    public bool Thermal => Paper is PaperSize.Thermal80 or PaperSize.Thermal58;
    /// <summary>The document's layout switches (the defaults when none were given).</summary>
    public DocumentLayout Doc => Layout ?? DocumentLayout.Default;
}

/// <summary>
/// One document to lay out: its number, a stamp (Draft, Cancelled…), the body drawn for a copy, and the words a footer QR
/// carries. <paramref name="Blank"/>: only the letterhead and footer (a blank letterhead to write a letter on).
/// </summary>
public sealed record PrintPage(string Number, string? Stamp, Func<PrintOptions, string> Body, string? QrText = null, bool Blank = false);

/// <summary>
/// The page every printed document shares (module 01d): paper size, letterhead, title and number, then the document's own
/// body, terms, signatures and footer; once per copy. The company's print design sets the colour, corners, borders, table
/// style, fonts and the letterhead (a ready design's, or one placed by hand); the document's layout adds margins, a watermark,
/// a stamp box, a QR and page numbers. A4 / A5 get a full letterhead; thermal rolls a compact, black-only one.
/// On screen (the preview) each copy is drawn as a sheet of paper.
/// </summary>
public static class PrintLayout
{
    public static readonly string[] CopyNames = ["Customer copy", "Office copy", "Store copy"];

    public static string Render(PrintLetterhead lh, PrintOptions o, PrintPage page, string assetBase, DateTimeOffset printedAt, PrintDesign? design = null)
    {
        var d = design ?? PrintDesigns.Default;
        var doc = o.Doc;
        var html = new StringBuilder();
        var title = page.Blank ? lh.Name : $"{o.Title} {page.Number}".Trim();
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(H(title)).Append("</title>")
            .Append("<style id=\"page-size\">").Append(PageRule(o.Paper, doc.Margins, doc.PageNumbers && !o.Thermal)).Append("</style><style>")
            .Append(Css(o, d, assetBase)).Append("</style></head><body class=\"").Append(BodyClass(o, d)).Append("\">");

        var watermark = o.Thermal ? null : Watermark(lh, o);
        if (watermark is not null) html.Append("<div class=\"wm wm-print\">").Append(watermark).Append("</div>");

        var copies = page.Blank ? 1 : o.Copies;
        for (var i = 0; i < copies; i++)
        {
            html.Append("<section class=\"copy\">");
            if (watermark is not null) html.Append("<div class=\"wm wm-screen\">").Append(watermark).Append("</div>");
            html.Append(o.Thermal || d.Header == HeaderMode.Auto ? AutoLetterhead(lh, o, d) : CustomLetterhead(lh, o, d));
            html.Append("<div class=\"body\">");
            if (page.Blank)
            {
                html.Append("<div class=\"blank\"></div>");
                if (o.Footer is { Length: > 0 }) html.Append(Block("foot", $"<div class=\"foot\"><span>{H(o.Footer)}</span></div>"));
                html.Append("</div></section>");
                continue;
            }
            var head = new StringBuilder("<div class=\"doc-head\"><div><div class=\"doc-title\">").Append(H(o.Title)).Append("</div>");
            if (o.Copies > 1) head.Append("<div class=\"copy-name\">").Append(CopyNames[i]).Append("</div>");
            head.Append("</div><div class=\"doc-no\">").Append(H(page.Number)).Append("</div></div>");
            if (page.Stamp is { Length: > 0 }) head.Append("<div class=\"stamp\">").Append(H(page.Stamp)).Append("</div>");
            html.Append(Block("head", head.ToString()));
            html.Append(page.Body(o));
            if (doc.BankDetails && lh.BankDetails is { Length: > 0 })
                html.Append(Block("bank", $"<div class=\"bank\"><span>Bank details</span><div>{Lines(lh.BankDetails)}</div></div>"));
            if (o.Terms is { Length: > 0 }) html.Append(Block("terms", $"<div class=\"terms\"><b>Terms</b><div>{Lines(o.Terms)}</div></div>"));
            var end = End(o, page);
            if (end.Length > 0) html.Append(Block("end", end));
            html.Append(Block("foot", $"<div class=\"foot\"><span>{H(o.Footer)}</span><span>Printed {H(Date(printedAt, true))}</span></div>"));
            html.Append("</div></section>");
        }
        return html.Append("</body></html>").ToString();
    }

    /// <summary>
    /// One part of the page body, marked for the designer (which measures it on the preview) and styled by the design's
    /// block settings: hidden, its text size and its place in the order.
    /// </summary>
    public static string Block(string key, string inner) => $"<div class=\"blk\" data-block=\"{key}\">{inner}</div>";

    /// <summary>The design's block settings as CSS. The body becomes a column only when a block was moved.</summary>
    private static string BlockCss(PrintDesign d)
    {
        var blocks = d.Blocks ?? [];
        if (blocks.Count == 0) return "";
        var sb = new StringBuilder();
        var moved = blocks.Any(b => b.Order != DefaultOrder(b.Key));
        if (moved)
        {
            sb.Append(".body { display: flex; flex-direction: column; }\n");
            foreach (var key in PrintDesigns.BlockKeys)
                sb.Append(".body > [data-block=\"").Append(key).Append("\"] { order: ")
                    .Append(blocks.FirstOrDefault(b => b.Key == key)?.Order ?? DefaultOrder(key)).Append("; }\n");
        }
        foreach (var b in blocks)
        {
            if (b.Hidden) sb.Append("[data-block=\"").Append(b.Key).Append("\"] { display: none; }\n");
            else if (b.Scale != 100) sb.Append("[data-block=\"").Append(b.Key).Append("\"] { font-size: ").Append(b.Scale).Append("%; }\n");
        }
        return sb.ToString();
    }

    private static int DefaultOrder(string key) => Math.Max(0, PrintDesigns.BlockKeys.ToList().IndexOf(key)) * 2;

    /// <summary>
    /// The @page rule. A thermal roll's length is set to the content when printing (see the print service / PDF renderer).
    /// Page numbers go in the bottom margin ("Page 1 of 2"; with several copies the count runs over all of them).
    /// </summary>
    public static string PageRule(PaperSize paper, MarginSize margins = MarginSize.Normal, bool pageNumbers = false)
    {
        if (paper is PaperSize.Thermal80 or PaperSize.Thermal58) return $"@page {{ size: {WidthMm(paper)}mm 297mm; margin: 0; }}";
        var m = MarginMm(paper, margins);
        var size = paper == PaperSize.A5 ? "A5" : "A4";
        if (!pageNumbers) return $"@page {{ size: {size}; margin: {m}mm; }}";
        return $"@page {{ size: {size}; margin: {m}mm {m}mm {Math.Max(m, 10)}mm; "
            + "@bottom-right { content: \"Page \" counter(page) \" of \" counter(pages); font: 8pt 'Segoe UI', Arial, sans-serif; color: #5b6461; } }";
    }

    /// <summary>Width of the paper in mm.</summary>
    public static int WidthMm(PaperSize paper) => paper switch { PaperSize.A5 => 148, PaperSize.Thermal80 => 80, PaperSize.Thermal58 => 58, _ => 210 };

    public static int MarginMm(PaperSize paper, MarginSize margins) => (paper, margins) switch
    {
        (PaperSize.A5, MarginSize.Small) => 5,
        (PaperSize.A5, MarginSize.Large) => 12,
        (PaperSize.A5, _) => 8,
        (_, MarginSize.Small) => 6,
        (_, MarginSize.Large) => 16,
        _ => 10,
    };

    /// <summary>A QR code as an SVG data URL (black on white, quiet zone kept).</summary>
    public static string QrDataUrl(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(data).GetGraphic(4, "#000000", "#ffffff", true, SvgQRCode.SizingMode.ViewBoxAttribute);
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
    }

    private static string BodyClass(PrintOptions o, PrintDesign d)
    {
        var c = new StringBuilder(o.Thermal ? "thermal" : "sheet");
        if (o.Paper == PaperSize.Thermal58) c.Append(" w58");
        c.Append(" p-").Append(d.Preset.ToString().ToLowerInvariant());
        c.Append(" t-").Append(d.Table.ToString().ToLowerInvariant());
        return c.ToString();
    }

    private static string Contact(PrintLetterhead lh) =>
        string.Join(" · ", new[] { lh.Phone, lh.Email, lh.Website }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(H));

    private static string Tax(PrintLetterhead lh) =>
        string.Join(" · ", new[] { lh.Ntn is { Length: > 0 } ? $"NTN {lh.Ntn}" : null, lh.Strn is { Length: > 0 } ? $"STRN {lh.Strn}" : null }
            .Where(x => x is not null).Select(H));

    /// <summary>The ready design's letterhead (and every thermal roll's): logo, name, tagline, contact lines, Urdu name.</summary>
    private static string AutoLetterhead(PrintLetterhead lh, PrintOptions o, PrintDesign d)
    {
        var contact = string.Join(" · ", new[] { lh.Address, lh.Phone, lh.Email, lh.Website }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(H));
        var tax = Tax(lh);
        var showLogo = o.ShowLogo && lh.LogoDataUrl is not null && !(o.Thermal && d.Thermal.LogoMm == 0);
        var logo = showLogo ? $"<img class=\"logo\" src=\"{lh.LogoDataUrl}\" alt=\"\">" : "";
        var ur = o.ShowUrdu && lh.NameUr is { Length: > 0 } ? $"<div class=\"lh-ur ur\" lang=\"ur\">{H(lh.NameUr)}</div>" : "";
        var urInside = o.Thermal || d.Preset == DesignPreset.Minimal;
        var sb = new StringBuilder("<header class=\"lh lh-auto").Append(d.HeaderLine ? " line" : "").Append("\" data-block=\"lh\">");
        sb.Append(logo).Append("<div class=\"lh-main\"><div class=\"lh-name\">").Append(H(lh.Name)).Append("</div>");
        if (urInside) sb.Append(ur);
        if (lh.Tagline is { Length: > 0 }) sb.Append("<div class=\"lh-tag\">").Append(H(lh.Tagline)).Append("</div>");
        if (contact.Length > 0) sb.Append("<div class=\"lh-line\">").Append(contact).Append("</div>");
        if (tax.Length > 0) sb.Append("<div class=\"lh-line\">").Append(tax).Append("</div>");
        if (lh.BranchLine is { Length: > 0 }) sb.Append("<div class=\"lh-line\">").Append(H(lh.BranchLine)).Append("</div>");
        sb.Append("</div>");
        if (!urInside) sb.Append(ur);
        return sb.Append("</header>").ToString();
    }

    /// <summary>The letterhead placed by hand: each element at its mm position on the A4 canvas, scaled to the paper's width.</summary>
    private static string CustomLetterhead(PrintLetterhead lh, PrintOptions o, PrintDesign d)
    {
        var contentWidth = WidthMm(o.Paper) - 2 * MarginMm(o.Paper, o.Doc.Margins);
        var zoom = (decimal)contentWidth / PrintDesigns.CanvasWidth;
        var sb = new StringBuilder("<header class=\"lh lh-free").Append(d.HeaderLine ? " line" : "").Append("\" data-block=\"lh\" style=\"height:")
            .Append(PrintDesigns.Mm(d.HeaderHeight * zoom)).Append("mm\"><div class=\"lh-canvas\" style=\"height:").Append(PrintDesigns.Mm(d.HeaderHeight))
            .Append("mm;zoom:").Append(zoom.ToString("0.####", CultureInfo.InvariantCulture)).Append("\">");
        foreach (var e in d.Elements)
        {
            var inner = ElementContent(e, lh, o);
            if (inner is null) continue;
            sb.Append("<div class=\"el k-").Append(e.Kind.ToString().ToLowerInvariant()).Append(e.Accent ? " accent" : "").Append("\" data-el=\"")
                .Append(H(e.Id)).Append("\" style=\"left:")
                .Append(PrintDesigns.Mm(e.X)).Append("mm;top:").Append(PrintDesigns.Mm(e.Y)).Append("mm;width:").Append(PrintDesigns.Mm(e.W))
                .Append("mm;height:").Append(PrintDesigns.Mm(e.H)).Append("mm;");
            if (e.Kind is not (HeaderElementKind.Logo or HeaderElementKind.Line or HeaderElementKind.Qr))
                sb.Append("font-size:").Append(e.Size).Append("px;font-weight:").Append(e.Bold ? 700 : 400).Append(';');
            sb.Append("text-align:").Append(e.Align.ToString().ToLowerInvariant()).Append(";justify-content:")
                .Append(e.Align switch { ElementAlign.Center => "center", ElementAlign.Right => "flex-end", _ => "flex-start" }).Append("\">")
                .Append(inner).Append("</div>");
        }
        return sb.Append("</div></header>").ToString();
    }

    /// <summary>What an element shows; null = nothing to print (no logo uploaded, field empty, switched off).</summary>
    private static string? ElementContent(HeaderElement e, PrintLetterhead lh, PrintOptions o)
    {
        static string? Text(string? v) => string.IsNullOrWhiteSpace(v) ? null : H(v);
        return e.Kind switch
        {
            HeaderElementKind.Logo => o.ShowLogo && lh.LogoDataUrl is not null ? $"<img src=\"{lh.LogoDataUrl}\" alt=\"\">" : null,
            HeaderElementKind.Name => H(lh.Name),
            HeaderElementKind.NameUr => o.ShowUrdu && lh.NameUr is { Length: > 0 } ? $"<span class=\"ur\" lang=\"ur\">{H(lh.NameUr)}</span>" : null,
            HeaderElementKind.Tagline => Text(lh.Tagline),
            HeaderElementKind.Address => Text(lh.Address),
            HeaderElementKind.Contact => Contact(lh) is { Length: > 0 } c ? c : null,
            HeaderElementKind.Tax => Tax(lh) is { Length: > 0 } t ? t : null,
            HeaderElementKind.Branch => Text(lh.BranchLine),
            HeaderElementKind.Text => Text(e.Text),
            HeaderElementKind.Line => "<i></i>",
            HeaderElementKind.Qr => (e.Text ?? lh.Website ?? lh.Phone) is { Length: > 0 } q ? $"<img src=\"{QrDataUrl(q)}\" alt=\"\">" : null,
            _ => null,
        };
    }

    private static string? Watermark(PrintLetterhead lh, PrintOptions o)
    {
        var w = o.Doc.Watermark;
        var contentWidth = WidthMm(o.Paper) - 2 * MarginMm(o.Paper, o.Doc.Margins);
        var width = contentWidth * w.Size / 100m;
        var style = $"opacity:{(w.Opacity / 100m).ToString("0.00", CultureInfo.InvariantCulture)};transform:translate(-50%,-50%) rotate({w.Angle}deg)";
        switch (w.Kind)
        {
            case WatermarkKind.Logo when lh.LogoDataUrl is not null:
                return $"<img src=\"{lh.LogoDataUrl}\" alt=\"\" style=\"width:{PrintDesigns.Mm(width)}mm;{style}\">";
            case WatermarkKind.Text when w.Text is { Length: > 0 }:
                // a letter is about 0.62 of the font size wide: the word fills the chosen width
                var size = width / Math.Max(1, w.Text.Length * 0.62m);
                return $"<span style=\"font-size:{PrintDesigns.Mm(Math.Min(size, 120))}mm;{style}\">{H(w.Text)}</span>";
            default:
                return null;
        }
    }

    /// <summary>Signature lines, then the stamp space and the QR beside them.</summary>
    private static string End(PrintOptions o, PrintPage page)
    {
        var doc = o.Doc;
        var stamp = doc.StampBox && !o.Thermal;
        var qr = doc.Qr && page.QrText is { Length: > 0 };
        if (o.Signatures.Count == 0 && !stamp && !qr) return "";
        var sb = new StringBuilder("<div class=\"end\">");
        if (o.Signatures.Count > 0)
        {
            sb.Append("<div class=\"sign\" style=\"grid-template-columns:repeat(").Append(o.Thermal ? 1 : o.Signatures.Count).Append(",1fr)\">");
            foreach (var s in o.Signatures) sb.Append("<div>").Append(H(s)).Append("</div>");
            sb.Append("</div>");
        }
        else sb.Append("<div class=\"spacer\"></div>");
        if (stamp) sb.Append("<div class=\"stampbox\">Company stamp</div>");
        if (qr) sb.Append("<img class=\"qr\" src=\"").Append(QrDataUrl(page.QrText!)).Append("\" alt=\"\">");
        return sb.Append("</div>").ToString();
    }

    private static string FontStack(DesignFont font) => font switch
    {
        DesignFont.Serif => "Georgia, Cambria, 'Times New Roman', serif",
        DesignFont.Narrow => "'Arial Narrow', 'Roboto Condensed', 'Segoe UI', Arial, sans-serif",
        _ => "'Segoe UI', Arial, Helvetica, sans-serif",
    };

    private static string Css(PrintOptions o, PrintDesign d, string assetBase)
    {
        var fs = d.FontSize switch { TextSize.Small => "10px", TextSize.Large => "12.5px", _ => "11px" };
        var radius = d.Radius switch { DesignRadius.None => "0", DesignRadius.Round => "10px", _ => "5px" };
        var bw = d.Border switch { DesignBorder.None => "0", DesignBorder.Thick => "2px", _ => "1px" };
        var margin = MarginMm(o.Paper, o.Doc.Margins);
        var t = d.Thermal;
        return $$"""
        @font-face { font-family: 'Noto Nastaliq Urdu'; src: url('{{assetBase}}fonts/NotoNastaliqUrdu.ttf') format('truetype'); font-display: block; }
        :root { --accent: {{d.Color}}; --soft: color-mix(in srgb, {{d.Color}} 8%, #fff); --r: {{radius}}; --bw: {{bw}}; --ink: #1f2a2a; --muted: #5b6461; --rule: #e1ded6; }
        * { box-sizing: border-box; }
        html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { margin: 0; font: {{fs}}/1.4 {{FontStack(d.Font)}}; color: var(--ink); {{(d.Font == DesignFont.Narrow ? "font-stretch: condensed;" : "")}} }
        .ur { font-family: 'Noto Nastaliq Urdu', serif; direction: rtl; unicode-bidi: isolate; line-height: 2; }
        .copy { position: relative; break-after: page; }
        .copy:last-child { break-after: auto; }
        .lh { display: flex; align-items: center; gap: 12px; padding-bottom: 8px; }
        .lh.line { border-bottom: 2px solid var(--accent); }
        .logo { height: 56px; max-width: 120px; object-fit: contain; }
        .lh-main { flex: 1; min-width: 0; }
        .lh-name { font-size: {{d.NameSize}}px; font-weight: 700; letter-spacing: .2px; color: var(--accent); text-transform: uppercase; line-height: 1.2; }
        .lh-tag { color: var(--muted); font-style: italic; }
        .lh-line { color: var(--muted); font-size: .91em; }
        .lh-ur { font-size: {{d.UrduSize}}px; color: var(--accent); text-align: right; }
        .lh-free { display: block; padding: 0; position: relative; margin-bottom: 4px; }
        .lh-canvas { position: relative; width: {{PrintDesigns.Mm(PrintDesigns.CanvasWidth)}}mm; }
        .el { position: absolute; display: flex; align-items: center; overflow: hidden; line-height: 1.2; color: var(--ink); white-space: nowrap; }
        .el.accent { color: var(--accent); }
        .el.k-tagline { font-style: italic; color: var(--muted); }
        .el.k-address, .el.k-contact, .el.k-tax, .el.k-branch { color: var(--muted); white-space: normal; }
        .el.k-text { white-space: pre-line; }
        .el img { max-width: 100%; max-height: 100%; object-fit: contain; }
        .el.k-line i { display: block; width: 100%; height: 0; border-top: 1.5px solid var(--accent); }
        .el .ur { line-height: 1.9; }
        .doc-head { display: flex; justify-content: space-between; align-items: flex-end; margin: 10px 0 8px; }
        .doc-title { font-size: 1.36em; font-weight: 700; text-transform: uppercase; letter-spacing: 1px; }
        .copy-name { color: var(--muted); font-size: .91em; }
        .doc-no { font-size: 1.27em; font-weight: 700; color: var(--accent); font-variant-numeric: tabular-nums; }
        .stamp { display: inline-block; margin-bottom: 8px; padding: 2px 8px; border: 1.5px solid #b54747; color: #b54747; border-radius: 4px; font-weight: 700; }
        .facts { display: grid; grid-template-columns: repeat(4, 1fr); gap: 6px; margin-bottom: 8px; }
        .facts div, .box, .note, .bank { border: var(--bw) solid var(--rule); border-radius: var(--r); padding: 5px 7px; }
        .facts span, .box > span, .note span, .bank span { display: block; color: var(--muted); font-size: .86em; }
        .facts b { font-variant-numeric: tabular-nums; }
        .parties { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; margin-bottom: 8px; }
        .box b { font-size: 1.09em; }
        .box .ur { display: block; text-align: left; font-size: 1.09em; }
        table.lines { width: 100%; border-collapse: separate; border-spacing: 0; border-radius: var(--r); overflow: hidden; }
        .lines th { background: var(--accent); color: #fff; font-weight: 600; text-align: left; }
        .lines th, .lines td { padding: 4px 6px; vertical-align: top; }
        .sheet.t-grid .lines th, .sheet.t-grid .lines td { border-right: 1px solid #d9d6ce; border-bottom: 1px solid #d9d6ce; }
        .sheet.t-grid .lines tr > :first-child { border-left: 1px solid #d9d6ce; }
        .sheet.t-grid .lines th { border-color: color-mix(in srgb, var(--accent) 70%, #fff); }
        .sheet.t-rows .lines td, .sheet.t-zebra .lines td { border-bottom: 1px solid var(--rule); }
        .sheet.t-zebra .lines tbody tr:nth-child(even) td { background: var(--soft); }
        .lines tr { break-inside: avoid; }
        .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
        .lines th.num { text-align: right; }
        .lines th.sno { text-align: center; }
        .sno { width: 26px; text-align: center; }
        .sub { display: block; color: var(--muted); font-size: .86em; }
        .lines .ur { display: block; font-size: 1.09em; text-align: left; }
        .lines tfoot td { background: var(--soft); font-weight: 700; }
        .after { display: grid; grid-template-columns: 1fr 260px; gap: 10px; margin-top: 8px; align-items: start; }
        table.totals { width: 100%; border-collapse: collapse; }
        .totals td { padding: 3px 6px; border-bottom: 1px solid #ece9e2; }
        .totals tr.grand td { font-size: 1.18em; font-weight: 700; border-top: 2px solid var(--accent); border-bottom: 2px solid var(--accent); }
        .words { font-style: italic; color: var(--muted); }
        .note { margin-bottom: 8px; }
        .bank { margin-top: 10px; max-width: 60%; }
        .terms { margin-top: 10px; font-size: .91em; color: #3b4542; }
        .end { display: flex; align-items: flex-end; gap: 18px; margin-top: 46px; }
        .end .spacer { flex: 1; }
        .sign { flex: 1; display: grid; gap: 28px; }
        .sign div { border-top: 1px solid var(--ink); padding-top: 3px; text-align: center; font-size: .91em; }
        .stampbox { width: 34mm; height: 24mm; border: 1px dashed #9aa19e; border-radius: var(--r); color: #9aa19e; font-size: .86em; display: flex; align-items: center; justify-content: center; }
        .qr { width: 22mm; height: 22mm; }
        .foot { display: flex; justify-content: space-between; gap: 8px; margin-top: 14px; color: var(--muted); font-size: .86em; }
        .blank { height: 180mm; }
        .wm { pointer-events: none; z-index: 5; }
        .wm > * { position: absolute; top: 50%; left: 50%; color: var(--accent); font-weight: 800; white-space: nowrap; letter-spacing: 2px; }
        .wm-print { display: none; }
        {{BlockCss(d)}}

        /* Modern: the letterhead on a band of the theme colour. */
        .sheet.p-modern .lh-auto { background: var(--accent); color: #fff; padding: 12px 14px; border-radius: var(--r); }
        .sheet.p-modern .lh-auto .lh-name, .sheet.p-modern .lh-auto .lh-ur { color: #fff; }
        .sheet.p-modern .lh-auto .lh-line, .sheet.p-modern .lh-auto .lh-tag { color: rgb(255 255 255 / .85); }
        .sheet.p-modern .lh-auto .logo { background: #fff; border-radius: var(--r); padding: 4px; }
        .sheet.p-modern .doc-title { color: var(--accent); }
        /* Minimal: centred, quiet; the table header is a rule, not a fill. */
        .sheet.p-minimal .lh-auto { flex-direction: column; text-align: center; gap: 2px; }
        .sheet.p-minimal .lh-auto.line { border-bottom-width: 1px; }
        .sheet.p-minimal .lh-name { text-transform: none; color: var(--ink); }
        .sheet.p-minimal .lh-auto .lh-ur { text-align: center; color: var(--ink); }
        .sheet.p-minimal .logo { height: 42px; }
        .sheet.p-minimal .lines th { background: none; color: var(--accent); border-bottom: 1.5px solid var(--accent); }
        .sheet.p-minimal .doc-title { letter-spacing: 2.5px; font-weight: 600; }

        /* Thermal roll: black only, one column, compact. */
        body.thermal { font-size: {{t.FontSize}}px; color: #000; }
        .thermal .copy { padding: 3mm 3mm 4mm; }
        .thermal .lh { flex-direction: column; text-align: center; gap: 2px; border-bottom: 1px dashed #000; background: none; padding: 0 0 6px; border-radius: 0; }
        .thermal .logo { height: {{t.LogoMm}}mm; filter: grayscale(1) contrast(1.4); background: none; padding: 0; }
        .thermal .lh-name { font-size: {{t.NameSize}}px; color: #000; }
        .thermal .lh-ur { text-align: center; color: #000; font-size: {{t.UrduSize}}px; }
        .thermal .lh-line, .thermal .lh-tag, .thermal .sub, .thermal .copy-name, .thermal .foot, .thermal .words { color: #000; }
        .thermal .doc-head { flex-direction: column; align-items: center; margin: 4px 0; }
        .thermal .doc-title { font-size: 1.18em; color: #000; }
        .thermal .doc-no { color: #000; font-size: 1.09em; }
        .thermal .stamp { display: block; text-align: center; color: #000; border-color: #000; }
        .thermal .facts, .thermal .parties { grid-template-columns: 1fr; gap: 0; }
        .thermal .facts div, .thermal .box { border: 0; border-radius: 0; padding: 1px 0; display: flex; justify-content: space-between; gap: 6px; }
        .thermal .facts span, .thermal .box > span { display: inline; color: #000; }
        .thermal .box { display: block; border-top: 1px dashed #000; padding-top: 3px; }
        .thermal .box > span { display: block; }
        .thermal table.lines { border-radius: 0; }
        .thermal table.lines th { background: none; color: #000; border: 0; border-bottom: 1px solid #000; padding: 2px 0; }
        .thermal table.lines td { border: 0; padding: 2px 0; background: none !important; }
        .thermal .lines tr.item td { padding-top: 4px; }
        .thermal .lines tfoot td { background: none; border-top: 1px solid #000; }
        .thermal .after { grid-template-columns: 1fr; }
        .thermal .totals td { border-bottom: 0; padding: 1px 0; }
        .thermal .totals tr.grand td { border-top: 1px solid #000; border-bottom: 1px solid #000; }
        .thermal .note, .thermal .bank { border: 0; border-top: 1px dashed #000; border-radius: 0; padding: 3px 0; max-width: none; }
        .thermal .note span, .thermal .bank span { color: #000; }
        .thermal .end { flex-direction: column; align-items: stretch; margin-top: 28px; gap: 10px; }
        .thermal .sign { gap: 22px; }
        .thermal .qr { align-self: center; }
        .thermal .foot { flex-direction: column; align-items: center; text-align: center; border-top: 1px dashed #000; padding-top: 3px; }
        body.w58 { font-size: {{Math.Max(8, t.FontSize - 1)}}px; }

        /* The watermark repeats on every printed page; on screen it sits on each sheet. */
        @media print {
          .wm-print { display: block; position: fixed; inset: 0; }
          .wm-screen { display: none; }
        }
        /* The preview: each copy drawn as a sheet of paper. */
        @media screen {
          html { background: #e9e6df; }
          body { padding: 12px 0; }
          .copy { background: #fff; margin: 0 auto 12px; box-shadow: 0 1px 4px rgb(0 0 0 / .18); overflow: hidden; }
          body.sheet .copy { width: {{WidthMm(o.Paper)}}mm; min-height: {{(o.Paper == PaperSize.A5 ? 210 : 297)}}mm; padding: {{margin}}mm; }
          body.thermal .copy { width: {{WidthMm(o.Paper)}}mm; }
          .wm-screen { position: absolute; inset: 0; }
        }
        """;
    }
}
