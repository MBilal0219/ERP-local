using System.Text;
using EAS.PropertyERP.Core.Printing;
using static EAS.PropertyERP.Modules.Printing.PrintFormat;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>The letterhead as printed: the company's details, resolved (name falls back to the company's name).</summary>
public sealed record PrintLetterhead(
    string Name, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website, string? Ntn, string? Strn,
    string? LogoDataUrl, string? BranchLine);

/// <summary>How one document prints, resolved from its settings row (or the defaults).</summary>
public sealed record PrintOptions(
    PaperSize Paper, string Title, bool ShowLogo, bool ShowUrdu, string? Terms, string? Footer, IReadOnlyList<string> Signatures, int Copies)
{
    public bool Thermal => Paper is PaperSize.Thermal80 or PaperSize.Thermal58;
}

/// <summary>One document to lay out: its number, a stamp (Draft, Cancelled…) and the body drawn for a copy.</summary>
public sealed record PrintPage(string Number, string? Stamp, Func<PrintOptions, string> Body);

/// <summary>
/// The page every printed document shares (module 01d): paper size, letterhead, title and number, then the document's own
/// body, terms, signatures and footer; once per copy. A4 / A5 get a full letterhead; thermal rolls a compact, black-only one.
/// On screen (the preview) each copy is drawn as a sheet of paper.
/// </summary>
public static class PrintLayout
{
    public static readonly string[] CopyNames = ["Customer copy", "Office copy", "Store copy"];

    public static string Render(PrintLetterhead lh, PrintOptions o, PrintPage page, string assetBase, DateTimeOffset printedAt)
    {
        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>")
            .Append(H($"{o.Title} {page.Number}".Trim())).Append("</title>")
            .Append("<style id=\"page-size\">").Append(PageRule(o.Paper)).Append("</style><style>").Append(Css(o, assetBase)).Append("</style></head><body class=\"")
            .Append(o.Thermal ? "thermal" : "sheet").Append(o.Paper == PaperSize.Thermal58 ? " w58" : "").Append("\">");
        for (var i = 0; i < o.Copies; i++)
        {
            html.Append("<section class=\"copy\">");
            html.Append(Letterhead(lh, o));
            html.Append("<div class=\"doc-head\"><div><div class=\"doc-title\">").Append(H(o.Title)).Append("</div>");
            if (o.Copies > 1) html.Append("<div class=\"copy-name\">").Append(CopyNames[i]).Append("</div>");
            html.Append("</div><div class=\"doc-no\">").Append(H(page.Number)).Append("</div></div>");
            if (page.Stamp is { Length: > 0 }) html.Append("<div class=\"stamp\">").Append(H(page.Stamp)).Append("</div>");
            html.Append(page.Body(o));
            if (o.Terms is { Length: > 0 }) html.Append("<div class=\"terms\"><b>Terms</b><div>").Append(Lines(o.Terms)).Append("</div></div>");
            if (o.Signatures.Count > 0)
            {
                html.Append("<div class=\"sign\" style=\"grid-template-columns:repeat(").Append(o.Thermal ? 1 : o.Signatures.Count).Append(",1fr)\">");
                foreach (var s in o.Signatures) html.Append("<div>").Append(H(s)).Append("</div>");
                html.Append("</div>");
            }
            html.Append("<div class=\"foot\"><span>").Append(H(o.Footer)).Append("</span><span>Printed ").Append(H(Date(printedAt, true))).Append("</span></div>");
            html.Append("</section>");
        }
        return html.Append("</body></html>").ToString();
    }

    /// <summary>The @page rule. A thermal roll's length is set to the content when printing (see the print service / PDF renderer).</summary>
    public static string PageRule(PaperSize paper) => paper switch
    {
        PaperSize.A5 => "@page { size: A5; margin: 8mm; }",
        PaperSize.Thermal80 => "@page { size: 80mm 297mm; margin: 0; }",
        PaperSize.Thermal58 => "@page { size: 58mm 297mm; margin: 0; }",
        _ => "@page { size: A4; margin: 10mm; }",
    };

    /// <summary>Width of the paper in mm (thermal rolls).</summary>
    public static int WidthMm(PaperSize paper) => paper switch { PaperSize.A5 => 148, PaperSize.Thermal80 => 80, PaperSize.Thermal58 => 58, _ => 210 };

    private static string Letterhead(PrintLetterhead lh, PrintOptions o)
    {
        var contact = string.Join(" · ", new[] { lh.Address, lh.Phone, lh.Email, lh.Website }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(H));
        var tax = string.Join(" · ", new[] { lh.Ntn is { Length: > 0 } ? $"NTN {lh.Ntn}" : null, lh.Strn is { Length: > 0 } ? $"STRN {lh.Strn}" : null }
            .Where(x => x is not null).Select(H));
        var logo = o.ShowLogo && lh.LogoDataUrl is not null ? $"<img class=\"logo\" src=\"{lh.LogoDataUrl}\" alt=\"\">" : "";
        var ur = o.ShowUrdu && lh.NameUr is { Length: > 0 } ? $"<div class=\"lh-ur ur\" lang=\"ur\">{H(lh.NameUr)}</div>" : "";
        var sb = new StringBuilder("<header class=\"lh\">");
        sb.Append(logo).Append("<div class=\"lh-main\"><div class=\"lh-name\">").Append(H(lh.Name)).Append("</div>");
        if (o.Thermal) sb.Append(ur);
        if (lh.Tagline is { Length: > 0 }) sb.Append("<div class=\"lh-tag\">").Append(H(lh.Tagline)).Append("</div>");
        if (contact.Length > 0) sb.Append("<div class=\"lh-line\">").Append(contact).Append("</div>");
        if (tax.Length > 0) sb.Append("<div class=\"lh-line\">").Append(tax).Append("</div>");
        if (lh.BranchLine is { Length: > 0 }) sb.Append("<div class=\"lh-line\">").Append(H(lh.BranchLine)).Append("</div>");
        sb.Append("</div>");
        if (!o.Thermal) sb.Append(ur);
        return sb.Append("</header>").ToString();
    }

    private static string Css(PrintOptions o, string assetBase) => $$"""
        @font-face { font-family: 'Noto Nastaliq Urdu'; src: url('{{assetBase}}fonts/NotoNastaliqUrdu.ttf') format('truetype'); font-display: block; }
        * { box-sizing: border-box; }
        html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { margin: 0; font: 11px/1.4 'Segoe UI', Arial, Helvetica, sans-serif; color: #1f2a2a; }
        .ur { font-family: 'Noto Nastaliq Urdu', serif; direction: rtl; unicode-bidi: isolate; line-height: 2; }
        .copy { position: relative; break-after: page; }
        .copy:last-child { break-after: auto; }
        .lh { display: flex; align-items: center; gap: 12px; padding-bottom: 8px; border-bottom: 2px solid #0f4c4c; }
        .logo { height: 56px; max-width: 120px; object-fit: contain; }
        .lh-main { flex: 1; min-width: 0; }
        .lh-name { font-size: 19px; font-weight: 700; letter-spacing: .2px; color: #0f4c4c; text-transform: uppercase; }
        .lh-tag { color: #5b6461; font-style: italic; }
        .lh-line { color: #5b6461; font-size: 10px; }
        .lh-ur { font-size: 20px; color: #0f4c4c; text-align: right; }
        .doc-head { display: flex; justify-content: space-between; align-items: flex-end; margin: 10px 0 8px; }
        .doc-title { font-size: 15px; font-weight: 700; text-transform: uppercase; letter-spacing: 1px; }
        .copy-name { color: #5b6461; font-size: 10px; }
        .doc-no { font-size: 14px; font-weight: 700; color: #0f4c4c; font-variant-numeric: tabular-nums; }
        .stamp { display: inline-block; margin-bottom: 8px; padding: 2px 8px; border: 1.5px solid #b54747; color: #b54747; border-radius: 4px; font-weight: 700; }
        .facts { display: grid; grid-template-columns: repeat(4, 1fr); gap: 6px; margin-bottom: 8px; }
        .facts div, .box { border: 1px solid #e1ded6; border-radius: 6px; padding: 5px 7px; }
        .facts span, .box > span { display: block; color: #5b6461; font-size: 9.5px; }
        .facts b { font-variant-numeric: tabular-nums; }
        .parties { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; margin-bottom: 8px; }
        .box b { font-size: 12px; }
        table.lines { width: 100%; border-collapse: collapse; }
        .lines th { background: #0f4c4c; color: #fff; font-weight: 600; text-align: left; }
        .lines th, .lines td { border: 1px solid #d9d6ce; padding: 4px 6px; vertical-align: top; }
        .lines tr { break-inside: avoid; }
        .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
        .lines th.num { text-align: right; }
        .lines th.sno { text-align: center; }
        .sno { width: 26px; text-align: center; }
        .sub { display: block; color: #5b6461; font-size: 9.5px; }
        .lines .ur { display: block; font-size: 12px; text-align: left; }
        .lines tfoot td { background: #f4f1ea; font-weight: 700; }
        .after { display: grid; grid-template-columns: 1fr 260px; gap: 10px; margin-top: 8px; align-items: start; }
        table.totals { width: 100%; border-collapse: collapse; }
        .totals td { padding: 3px 6px; border-bottom: 1px solid #ece9e2; }
        .totals tr.grand td { font-size: 13px; font-weight: 700; border-top: 2px solid #0f4c4c; border-bottom: 2px solid #0f4c4c; }
        .words { font-style: italic; color: #5b6461; }
        .note { border: 1px solid #e1ded6; border-radius: 6px; padding: 5px 7px; margin-bottom: 8px; }
        .note span { display: block; color: #5b6461; font-size: 9.5px; }
        .terms { margin-top: 10px; font-size: 10px; color: #3b4542; }
        .sign { display: grid; gap: 28px; margin-top: 46px; }
        .sign div { border-top: 1px solid #1f2a2a; padding-top: 3px; text-align: center; font-size: 10px; }
        .foot { display: flex; justify-content: space-between; gap: 8px; margin-top: 14px; color: #5b6461; font-size: 9.5px; }

        /* Thermal roll: black only, one column, compact. */
        body.thermal { font-size: 11px; color: #000; }
        .thermal .copy { padding: 3mm 3mm 4mm; }
        .thermal .lh { flex-direction: column; text-align: center; gap: 2px; border-bottom: 1px dashed #000; }
        .thermal .logo { height: 40px; filter: grayscale(1) contrast(1.4); }
        .thermal .lh-name { font-size: 15px; color: #000; }
        .thermal .lh-ur { text-align: center; color: #000; font-size: 16px; }
        .thermal .lh-line, .thermal .lh-tag, .thermal .sub, .thermal .copy-name, .thermal .foot, .thermal .words { color: #000; }
        .thermal .doc-head { flex-direction: column; align-items: center; margin: 4px 0; }
        .thermal .doc-title { font-size: 13px; }
        .thermal .doc-no { color: #000; font-size: 12px; }
        .thermal .stamp { display: block; text-align: center; color: #000; border-color: #000; }
        .thermal .facts, .thermal .parties { grid-template-columns: 1fr; gap: 0; }
        .thermal .facts div, .thermal .box { border: 0; border-radius: 0; padding: 1px 0; display: flex; justify-content: space-between; gap: 6px; }
        .thermal .facts span, .thermal .box > span { display: inline; color: #000; }
        .thermal .box { display: block; border-top: 1px dashed #000; padding-top: 3px; }
        .thermal .box > span { display: block; }
        .thermal table.lines th { background: none; color: #000; border: 0; border-bottom: 1px solid #000; padding: 2px 0; }
        .thermal table.lines td { border: 0; padding: 2px 0; }
        .thermal .lines tr.item td { padding-top: 4px; }
        .thermal .lines tfoot td { background: none; border-top: 1px solid #000; }
        .thermal .after { grid-template-columns: 1fr; }
        .thermal .totals td { border-bottom: 0; padding: 1px 0; }
        .thermal .totals tr.grand td { border-top: 1px solid #000; border-bottom: 1px solid #000; }
        .thermal .note { border: 0; border-top: 1px dashed #000; border-radius: 0; padding: 3px 0; }
        .thermal .note span { color: #000; }
        .thermal .sign { margin-top: 28px; gap: 22px; }
        .thermal .foot { flex-direction: column; align-items: center; text-align: center; border-top: 1px dashed #000; padding-top: 3px; }
        body.w58 { font-size: 10px; }

        /* The preview: each copy drawn as a sheet of paper. */
        @media screen {
          html { background: #e9e6df; }
          body { padding: 12px 0; }
          .copy { background: #fff; margin: 0 auto 12px; box-shadow: 0 1px 4px rgb(0 0 0 / .18); }
          body.sheet .copy { width: {{WidthMm(o.Paper)}}mm; min-height: {{(o.Paper == PaperSize.A5 ? 210 : 297)}}mm; padding: {{(o.Paper == PaperSize.A5 ? 8 : 10)}}mm; }
          body.thermal .copy { width: {{WidthMm(o.Paper)}}mm; }
        }
        """;
}
