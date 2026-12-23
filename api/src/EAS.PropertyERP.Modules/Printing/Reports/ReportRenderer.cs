using System.Globalization;
using System.Text;
using QRCoder;
using static EAS.PropertyERP.Modules.Printing.PrintFormat;

namespace EAS.PropertyERP.Modules.Printing.Reports;

/// <summary>
/// The report engine (module 01d): template + data = the printed document, as HTML for the browser and for headless Chrome.
/// <para>
/// The page is a stack of bands. Inside a band every element sits where it was placed (mm); a band is at least as tall as it
/// was designed and grows with text that needs more room (all its elements share one grid cell, each pushed down and right
/// by its own margins, so the cell is as tall as the tallest). The top band prints once, then each list: its headings (in a
/// table head, so they repeat on every page), the row band for each entry with group heads and totals around them, then
/// the bottom band. The page footer and the letterhead's footer sit at the foot of every page (fixed, with the same height
/// kept free by the frame's table foot); page numbers print in the page margin.
/// </para>
/// </summary>
public static class ReportRenderer
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <param name="letterhead">The company's letterhead, drawn when the template switches it on (A4 / A5).</param>
    public static string Render(ReportTemplate t, ReportSource source, ReportData data, LetterheadDesign? letterhead, string assetBase, string? title = null)
    {
        var ctx = new Ctx(t, source, data);
        var lh = t.Letterhead && !t.Thermal ? letterhead : null;
        var width = ReportRules.ContentWidth(t);
        var zoom = Math.Min(1, width / LetterheadDesign.DesignWidth);

        var body = new StringBuilder();
        if (lh is not null && lh.Header.Elements.Count > 0) body.Append(Letterhead(lh.Header, ctx, zoom, width, "lh-head"));
        body.Append(Band(t.Top, ctx, Scope.Doc, "b-top"));
        foreach (var s in t.Sections) Section(body, s, ctx);
        body.Append(Band(t.Bottom, ctx, Scope.Doc, "b-bottom keep"));

        var foot = new StringBuilder();
        decimal footHeight = 0;
        if (lh is not null && lh.Footer.Elements.Count > 0)
        {
            foot.Append(Letterhead(lh.Footer, ctx, zoom, width, "lh-foot"));
            footHeight += lh.Footer.Height * zoom;
        }
        if (t.Footer.Elements.Any(e => e.Type != ElementKind.PageNumber))
        {
            foot.Append(Band(t.Footer, ctx, Scope.Doc, "b-foot"));
            footHeight += t.Footer.Height;
        }

        var html = new StringBuilder()
            .Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(H(title ?? "Document")).Append("</title><style>")
            .Append(Css(t, assetBase)).Append("</style></head><body class=\"rp th-").Append(t.Theme.ToString().ToLowerInvariant())
            .Append(t.Thermal ? " thermal" : "").Append("\">");
        if (lh is not null && !t.Thermal) html.Append(Watermark(lh.Watermark, data, width));
        html.Append("<div class=\"paper\">");
        if (t.Thermal || footHeight == 0)
        {
            html.Append(body).Append(foot);
        }
        else
        {
            var spacer = Mm(footHeight + 2);
            html.Append("<div class=\"pf\">").Append(foot).Append("</div>")
                .Append("<table class=\"frame\"><tfoot><tr><td><div style=\"height:").Append(spacer).Append("\"></div></td></tr></tfoot><tbody><tr><td>")
                .Append(body).Append("</td></tr></tbody></table>");
        }
        return html.Append("</div></body></html>").ToString();
    }

    // ---- Lists ----

    private static void Section(StringBuilder html, ReportSection s, Ctx ctx)
    {
        var rows = ctx.Data.Lists.TryGetValue(s.List, out var list) ? list : [];
        // Groups gather their rows (stable: the order within a group is kept).
        IEnumerable<Dictionary<string, object?>> ordered = rows;
        foreach (var g in s.Groups.AsEnumerable().Reverse()) ordered = ordered.OrderBy(r => GroupKey(r, g, s.List), StringComparer.Ordinal);
        var sorted = s.Groups.Count == 0 ? rows : ordered.ToList();

        html.Append("<table class=\"sec\">");
        var headings = Band(s.Headings, ctx, new Scope(s.List, sorted, null), "b-head");
        if (s.RepeatHeadings) html.Append("<thead><tr><td>").Append(headings).Append("</td></tr></thead><tbody>");
        else html.Append("<tbody><tr class=\"r\"><td>").Append(headings).Append("</td></tr>");
        var running = new Dictionary<string, decimal>();
        Rows(html, s, sorted, 0, ctx, running);
        html.Append("</tbody></table>");
    }

    private static void Rows(StringBuilder html, ReportSection s, IReadOnlyList<Dictionary<string, object?>> rows, int level, Ctx ctx,
        Dictionary<string, decimal> running)
    {
        if (level == s.Groups.Count)
        {
            foreach (var row in rows)
            {
                var scope = new Scope(s.List, rows, row) { Running = running };
                html.Append("<tr class=\"r\"><td>").Append(Band(s.Row, ctx, scope, "b-row")).Append("</td></tr>");
            }
            return;
        }
        var g = s.Groups[level];
        var i = 0;
        while (i < rows.Count)
        {
            var key = GroupKey(rows[i], g, s.List);
            var part = new List<Dictionary<string, object?>>();
            while (i < rows.Count && GroupKey(rows[i], g, s.List) == key) part.Add(rows[i++]);
            var scope = new Scope(s.List, part, part[0]);
            if (g.Head.Elements.Count > 0 || g.Head.Height > 0)
                html.Append("<tr class=\"r gh\"><td>").Append(Band(g.Head, ctx, scope, "b-gh")).Append("</td></tr>");
            Rows(html, s, part, level + 1, ctx, running);
            if (g.Foot.Elements.Count > 0 || g.Foot.Height > 0)
                html.Append("<tr class=\"r gf\"><td>").Append(Band(g.Foot, ctx, scope, "b-gf")).Append("</td></tr>");
        }
    }

    /// <summary>What a row's group is: the field's value, or (for a date) its day, month or year, as text that sorts in order.</summary>
    private static string GroupKey(Dictionary<string, object?> row, ReportGroup g, string list)
    {
        var v = row.GetValueOrDefault(g.Field[(list.Length + 1)..]);
        if (v is DateOnly d)
            return g.DatePart switch
            {
                DatePart.Year => d.ToString("yyyy", Inv), DatePart.Month => d.ToString("yyyy-MM", Inv), _ => d.ToString("yyyy-MM-dd", Inv),
            };
        if (ReportFormat.IsNumber(v)) return ReportFormat.ToDecimal(v).ToString("000000000000000.0000", Inv);
        return ReportFormat.Text(v).Trim().ToLowerInvariant();
    }

    // ---- Values ----

    private sealed record Ctx(ReportTemplate Template, ReportSource Source, ReportData Data);

    /// <summary>Where a band is drawn: the document, or a list's rows (a group, all of them) and the row being drawn.</summary>
    private sealed record Scope(string? List, IReadOnlyList<Dictionary<string, object?>>? Rows, Dictionary<string, object?>? Row)
    {
        public static readonly Scope Doc = new(null, null, null);
        public Dictionary<string, decimal>? Running { get; init; }
    }

    private static (object? Value, FieldType Type) Lookup(string key, Ctx ctx, Scope scope)
    {
        var field = ReportSources.Find(ctx.Source, key, null);
        var type = field?.Type ?? FieldType.Text;
        var dot = key.IndexOf('.');
        if (dot > 0 && ctx.Source.List(key[..dot]) is { } list)
        {
            var name = key[(dot + 1)..];
            if (scope.Row is not null && scope.List == list.Key) return (scope.Row.GetValueOrDefault(name), type);
            var rows = Rows(list.Key, ctx, scope);
            return (rows.Count > 0 ? rows[0].GetValueOrDefault(name) : null, type);
        }
        return (ctx.Data.Fields.GetValueOrDefault(key), type);
    }

    /// <summary>The rows a total counts: the group's (or all of the list being drawn), else the whole list.</summary>
    private static IReadOnlyList<Dictionary<string, object?>> Rows(string list, Ctx ctx, Scope scope) =>
        scope.List == list && scope.Rows is not null ? scope.Rows : ctx.Data.Lists.TryGetValue(list, out var all) ? all : [];

    private static (object? Value, FieldType Type) FieldValue(ReportElement e, Ctx ctx, Scope scope)
    {
        var key = e.Field!;
        var (value, type) = Lookup(key, ctx, scope);
        var dot = key.IndexOf('.');
        if (e.Aggregate == Aggregate.None || dot <= 0 || ctx.Source.List(key[..dot]) is not { } list) return (value, type);
        var name = key[(dot + 1)..];
        if (e.Aggregate == Aggregate.Running)
        {
            if (scope.Running is null) return (value, type);
            var total = scope.Running.GetValueOrDefault(e.Id) + ReportFormat.ToDecimal(value);
            scope.Running[e.Id] = total;
            return (total, type);
        }
        var rows = Rows(list.Key, ctx, scope);
        var numbers = rows.Select(r => r.GetValueOrDefault(name)).Where(ReportFormat.IsNumber).Select(ReportFormat.ToDecimal).ToList();
        return e.Aggregate switch
        {
            Aggregate.Count => (rows.Count, FieldType.Number),
            Aggregate.Sum => (numbers.Sum(), type),
            Aggregate.Avg => (numbers.Count == 0 ? 0m : numbers.Average(), type),
            Aggregate.Min => (numbers.Count == 0 ? 0m : numbers.Min(), type),
            Aggregate.Max => (numbers.Count == 0 ? 0m : numbers.Max(), type),
            _ => (value, type),
        };
    }

    private static string Fill(string? text, Ctx ctx, Scope scope) => ReportFormat.Fill(text, k => Lookup(k, ctx, scope));

    // ---- Bands and elements ----

    private static string Letterhead(ReportBand band, Ctx ctx, decimal zoom, decimal width, string cls)
    {
        var center = width > LetterheadDesign.DesignWidth ? "margin:0 auto;" : "";
        return $"<div class=\"lh {cls}\" style=\"width:{Mm(LetterheadDesign.DesignWidth)};zoom:{Num(zoom)};{center}\">{Band(band, ctx, Scope.Doc, "b-lh")}</div>";
    }

    private static string Band(ReportBand band, Ctx ctx, Scope scope, string cls)
    {
        var sb = new StringBuilder("<div class=\"band ").Append(cls).Append("\" style=\"");
        if (!band.Shrink) sb.Append("min-height:").Append(Mm(band.Height)).Append(';');
        if (band.Fill is { } fill) sb.Append("background:").Append(fill).Append(';');
        sb.Append("\">");
        foreach (var e in band.Elements) sb.Append(Element(e, ctx, scope));
        return sb.Append("</div>").ToString();
    }

    private static string Element(ReportElement e, Ctx ctx, Scope scope)
    {
        if (e.ShowIf is { } showIf && ReportFormat.IsEmpty(Lookup(showIf, ctx, scope).Value)) return "";
        var box = new StringBuilder("margin-left:").Append(Mm(e.X)).Append(";margin-top:").Append(Mm(e.Y)).Append(";width:").Append(Mm(e.W)).Append(';');
        switch (e.Type)
        {
            case ElementKind.Text:
            case ElementKind.Field:
            {
                string text;
                if (e.Type == ElementKind.Text) text = Fill(e.Text, ctx, scope);
                else
                {
                    var (value, type) = FieldValue(e, ctx, scope);
                    text = ReportFormat.Value(value, type, e.Format, e.DateFormat, e.Decimals, e.BlankZero);
                    if (text.Length == 0) return "";
                    text = (e.Prefix ?? "") + text + (e.Suffix ?? "");
                }
                if (text.Length == 0 && e.Fill is null && e.Border == 0) return "";
                box.Append(e.CanGrow ? "min-height:" : "height:").Append(Mm(e.H)).Append(';');
                if (!e.CanGrow) box.Append("overflow:hidden;");
                TextStyle(box, e, ctx.Template);
                return $"<div class=\"el tx{(e.Font == ReportFont.Urdu ? " ur" : "")}\"{Dir(e.Dir)} style=\"{box}\">{H(text)}</div>";
            }
            case ElementKind.Line:
            {
                var stroke = $"{Pt(e.Border > 0 ? e.Border : 0.75m)} {Stroke(e.BorderStyle)} {e.BorderColor ?? "currentColor"}";
                return e.Vertical
                    ? $"<div class=\"el\" style=\"{box.Replace($"width:{Mm(e.W)};", "width:0;")}height:{Mm(e.H)};border-left:{stroke}\"></div>"
                    : $"<div class=\"el\" style=\"{box}height:0;border-top:{stroke}\"></div>";
            }
            case ElementKind.Box:
                box.Append("height:").Append(Mm(e.H)).Append(';').Append("background:").Append(e.Fill ?? "transparent").Append(';');
                if (e.Radius > 0) box.Append("border-radius:").Append(Mm(e.Radius)).Append(';');
                Border(box, e);
                return $"<div class=\"el\" style=\"{box}\"></div>";
            case ElementKind.Image:
            {
                var src = e.Image == "logo" ? ctx.Data.LogoDataUrl : e.Image;
                if (src is null) return "";
                var fit = e.Fit switch { ImageFit.Cover => "cover", ImageFit.Fill => "fill", _ => "contain" };
                box.Append("height:").Append(Mm(e.H)).Append(';');
                if (e.Radius > 0) box.Append("border-radius:").Append(Mm(e.Radius)).Append(";overflow:hidden;");
                return $"<div class=\"el\" style=\"{box}\"><img src=\"{H(src)}\" alt=\"\" style=\"object-fit:{fit}\"></div>";
            }
            case ElementKind.Qr:
            {
                var value = Fill(e.Text, ctx, scope);
                if (value.Trim().Length == 0) return "";
                box.Append("height:").Append(Mm(e.H)).Append(';');
                return $"<div class=\"el\" style=\"{box}\"><img src=\"{Qr(value, e.Color ?? "#000000")}\" alt=\"\" style=\"object-fit:contain\"></div>";
            }
            case ElementKind.Barcode:
            {
                var value = Fill(e.Text, ctx, scope);
                if (value.Trim().Length == 0) return "";
                box.Append("height:").Append(Mm(e.H)).Append(';');
                return $"<div class=\"el\" style=\"{box}\"><img src=\"{Barcodes.Svg(value, e.Barcode, e.ShowText, e.Color ?? "#000000", "#FFFFFF")}\" alt=\"\" style=\"object-fit:fill\"></div>";
            }
            default:
                return "";   // page numbers print in the page margin (see Css)
        }
    }

    private static void TextStyle(StringBuilder css, ReportElement e, ReportTemplate t)
    {
        if (e.Font != ReportFont.Theme) css.Append("font-family:").Append(FontStack(e.Font, t.Theme)).Append(';');
        if (e.Size is { } size) css.Append("font-size:").Append(Pt(size)).Append(';');
        if (e.Bold) css.Append("font-weight:700;");
        if (e.Italic) css.Append("font-style:italic;");
        if (e.Underline) css.Append("text-decoration:underline;");
        if (e.Color is { } color) css.Append("color:").Append(color).Append(';');
        css.Append("text-align:").Append(AlignCss(e.Align)).Append(';');
        if (e.VAlign != VerticalAlign.Top)
            css.Append("display:flex;flex-direction:column;justify-content:").Append(e.VAlign == VerticalAlign.Middle ? "center" : "flex-end").Append(';');
        if (e.Fill is { } fill) css.Append("background:").Append(fill).Append(';');
        if (e.Padding > 0) css.Append("padding:").Append(Mm(e.Padding)).Append(';');
        if (e.Radius > 0) css.Append("border-radius:").Append(Mm(e.Radius)).Append(';');
        Border(css, e);
    }

    private static void Border(StringBuilder css, ReportElement e)
    {
        if (e.Border > 0) css.Append("border:").Append(Pt(e.Border)).Append(' ').Append(Stroke(e.BorderStyle)).Append(' ').Append(e.BorderColor ?? "currentColor").Append(';');
    }

    private static string Watermark(Watermark w, ReportData data, decimal width)
    {
        var size = width * w.Size / 100;
        var style = $"opacity:{Num(w.Opacity / 100m)};transform:translate(-50%,-50%) rotate({w.Angle}deg);";
        return w.Kind switch
        {
            WatermarkKind.Text when w.Text is { Length: > 0 } text =>
                $"<div class=\"wm\" style=\"{style}width:{Mm(size)};font-size:{Mm(Math.Min(60, size / Math.Max(3, text.Length) * 1.6m))}\">{H(text)}</div>",
            WatermarkKind.Logo when data.LogoDataUrl is { } logo => $"<div class=\"wm\" style=\"{style}width:{Mm(size)}\"><img src=\"{H(logo)}\" alt=\"\"></div>",
            _ => "",
        };
    }

    private static string Qr(string value, string fg)
    {
        using var gen = new QRCodeGenerator();
        using var code = gen.CreateQrCode(value, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(code).GetGraphic(4, fg, "#FFFFFF", true, SvgQRCode.SizingMode.ViewBoxAttribute);
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
    }

    // ---- Page and theme ----

    public static string FontStack(ReportFont font, ReportTheme theme) => font switch
    {
        ReportFont.Serif => "Georgia, Cambria, 'Times New Roman', serif",
        ReportFont.Mono => "Consolas, 'Courier New', monospace",
        ReportFont.Narrow => "'Arial Narrow', 'Roboto Condensed', Arial, sans-serif",
        ReportFont.Urdu => "'Noto Nastaliq Urdu', serif",
        ReportFont.Sans => "'Segoe UI', Arial, Helvetica, sans-serif",
        _ => theme switch
        {
            ReportTheme.Classic => "Georgia, Cambria, 'Times New Roman', serif",
            ReportTheme.Compact => "Arial, Helvetica, sans-serif",
            _ => "'Segoe UI', Arial, Helvetica, sans-serif",
        },
    };

    /// <summary>Lines, fills and colours each theme gives the bands. Elements that set their own look keep it.</summary>
    private static string ThemeCss(ReportTheme theme) => theme switch
    {
        ReportTheme.Classic => """
            body { color: #111; }
            .b-head { border-top: 1pt solid #111; border-bottom: 1pt solid #111; background: #EDEDED; }
            .b-row { border-bottom: 0.5pt solid #B8B8B8; }
            .b-gh { border-bottom: 0.5pt solid #111; }
            .b-gf { border-top: 0.75pt solid #111; }
            """,
        ReportTheme.Minimal => """
            body { color: #1F2A2A; }
            .b-head { border-bottom: 0.75pt solid #1F2A2A; color: #6B7280; text-transform: uppercase; letter-spacing: 0.3pt; }
            .b-row { border-bottom: 0.3pt solid #E5E7EB; }
            .b-gh { color: var(--accent); }
            .b-gf { border-top: 0.5pt solid #9CA3AF; }
            """,
        ReportTheme.Compact => """
            body { color: #000; }
            .b-head { border-top: 0.75pt dashed #000; border-bottom: 0.75pt dashed #000; }
            .b-gf { border-top: 0.5pt dashed #000; }
            """,
        _ => """
            body { color: #1F2A2A; }
            .b-head { background: var(--accent); color: #FFFFFF; }
            .sec tbody tr.r:nth-child(even) .b-row { background: #F4F7F6; }
            .b-row { border-bottom: 0.3pt solid #E3E7E5; }
            .b-gh { color: var(--accent); border-bottom: 0.5pt solid var(--accent); }
            .b-gf { border-top: 0.5pt solid #D9D6CE; }
            """,
    };

    private static string Css(ReportTemplate t, string assetBase)
    {
        var (w, h) = ReportRules.Sheet(t.Paper, t.Orientation);
        var m = Mm(t.Margin);
        var pageRule = t.Thermal
            ? "@page { margin: 0; }" // a roll: the renderer cuts it as long as the content, a CSS size would shrink it onto a sheet
            : $"@page {{ size: {Mm(w)} {Mm(h)}; margin: {m};{PageNumberBox(t)}{NoBrowserHeaders(t)} }}";
        var baseSize = t.Theme == ReportTheme.Compact ? "8pt" : "9pt";
        return $$"""
        @font-face { font-family: 'Noto Nastaliq Urdu'; src: url('{{assetBase}}fonts/NotoNastaliqUrdu.ttf') format('truetype'); font-display: block; }
        {{pageRule}}
        * { box-sizing: border-box; }
        html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { margin: 0; font-family: {{FontStack(ReportFont.Theme, t.Theme)}}; font-size: {{baseSize}}; line-height: 1.3; --accent: {{t.Accent}}; }
        .paper { position: relative; width: {{Mm(ReportRules.ContentWidth(t))}}; background: #fff; }
        .band { display: grid; grid-template-columns: 100%; align-items: start; position: relative; }
        .band > .el { grid-area: 1 / 1; align-self: start; }
        .tx { white-space: pre-wrap; overflow-wrap: anywhere; }
        .ur { line-height: 1.75; unicode-bidi: isolate; }
        .el img { display: block; width: 100%; height: 100%; }
        table.sec, table.frame { width: 100%; border-collapse: collapse; }
        table.sec td, table.frame td { padding: 0; vertical-align: top; }
        .sec thead { display: table-header-group; }
        .sec tr.r { break-inside: avoid; }
        .sec tr.gh { break-after: avoid; }
        .keep { break-inside: avoid; }
        .frame tfoot { display: table-footer-group; }
        .pf { position: fixed; left: 0; right: 0; bottom: 0; }
        .lh-foot { margin-top: 0; }
        .wm { position: fixed; left: 50%; top: 50%; text-align: center; font-weight: 700; color: var(--accent); white-space: nowrap; z-index: -1; }
        .wm img { width: 100%; height: auto; display: block; }
        {{ThemeCss(t.Theme)}}
        @media screen {
          body { background: #E5E7EB; }
          .paper { width: {{Mm(w)}}; min-height: {{(t.Thermal ? "0" : Mm(h))}}; padding: {{m}}; margin: 8mm auto; box-shadow: 0 1px 4px rgba(0,0,0,.15); }
          .paper { display: flex; flex-direction: column; }
          .pf { position: static; order: 2; margin-top: auto; }
          .frame tfoot { display: none; }
        }
        @media print {
          .paper { {{(t.Thermal ? $"width: {Mm(w)}; padding: {m};" : "")}} }
        }
        """;
    }

    /// <summary>Page numbers print in the page's bottom margin: left, centre or right, after where the element was placed.</summary>
    private static string PageNumberBox(ReportTemplate t)
    {
        var e = t.Bands().SelectMany(b => b.Elements).FirstOrDefault(x => x.Type == ElementKind.PageNumber);
        if (e is null) return "";
        var width = ReportRules.ContentWidth(t);
        var cx = e.X + e.W / 2;
        var side = cx < width / 3 ? "left" : cx > width * 2 / 3 ? "right" : "center";
        var parts = new List<string>();
        var text = e.Text ?? "Page {page} of {pages}";
        var i = 0;
        while (i < text.Length)
        {
            var page = text.IndexOf("{page}", i, StringComparison.Ordinal);
            var pages = text.IndexOf("{pages}", i, StringComparison.Ordinal);
            var next = new[] { page, pages }.Where(x => x >= 0).DefaultIfEmpty(-1).Min();
            if (next < 0) { parts.Add(Quote(text[i..])); break; }
            if (next > i) parts.Add(Quote(text[i..next]));
            if (next == pages) { parts.Add("counter(pages)"); i = next + 7; }
            else { parts.Add("counter(page)"); i = next + 6; }
        }
        return $" @bottom-{side} {{ content: {string.Join(" ", parts)}; font-family: {FontStack(e.Font, t.Theme)}; font-size: {Pt(e.Size ?? 8)}; color: {e.Color ?? "#6B7280"}; }}";
    }

    /// <summary>
    /// The browser prints its own header and footer (title, date, the page's address, page x/y) in the page margin unless the
    /// page fills its margin boxes itself: empty ones keep the paper clean. The page number's box keeps its content.
    /// </summary>
    private static string NoBrowserHeaders(ReportTemplate t)
    {
        var used = PageNumberBox(t) is { Length: > 0 } box ? box.Trim().Split(' ')[0] : "";
        return string.Concat(new[] { "@top-left", "@top-center", "@top-right", "@bottom-left", "@bottom-center", "@bottom-right" }
            .Where(b => b != used).Select(b => $" {b} {{ content: \"\"; }}"));
    }

    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    private static string Dir(TextDirection d) => d switch { TextDirection.Rtl => " dir=\"rtl\"", TextDirection.Ltr => " dir=\"ltr\"", _ => " dir=\"auto\"" };
    private static string AlignCss(TextAlign a) => a switch { TextAlign.Center => "center", TextAlign.Right => "right", TextAlign.Justify => "justify", _ => "left" };
    private static string Stroke(StrokeStyle s) => s switch { StrokeStyle.Dashed => "dashed", StrokeStyle.Dotted => "dotted", _ => "solid" };
    private static string Num(decimal v) => Math.Round(v, 3).ToString("0.###", Inv);
    private static string Mm(decimal v) => Num(v) + "mm";
    private static string Pt(decimal v) => Num(v) + "pt";
}
