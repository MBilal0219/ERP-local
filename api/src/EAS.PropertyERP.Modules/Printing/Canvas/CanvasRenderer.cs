using System.Globalization;
using System.Text;
using QRCoder;
using static EAS.PropertyERP.Modules.Printing.PrintFormat;

namespace EAS.PropertyERP.Modules.Printing.Canvas;

/// <summary>
/// <see cref="Edit"/>: one sheet, every element exactly where it was placed (the designer draws its handles over it; a table
/// shows the rows that fit its box). <see cref="Print"/>: the document as it prints: a table grows with its list, what is
/// under it moves down, and it carries on to the next page with its heading.
/// </summary>
public enum CanvasRenderMode { Edit = 1, Print = 2 }

/// <summary>
/// The document engine (module 01d document designer): template + data = the printed page, as HTML for the browser and for
/// headless Chrome (PDF). Elements are absolutely placed in mm inside the page margins; only tables flow.
/// </summary>
public static class CanvasRenderer
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Render(CanvasTemplate t, CanvasData data, CanvasRenderMode mode, string assetBase, string? title = null)
    {
        var page = t.Page;
        var edit = mode == CanvasRenderMode.Edit;
        var visible = t.Elements.Where(e => !e.Hidden).ToList();
        var html = new StringBuilder()
            .Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(H(title ?? "Document")).Append("</title><style>")
            .Append(Css(t, visible, edit, assetBase));
        foreach (var e in visible.Where(e => e.Type == ElementType.Table)) html.Append(TableCss(e));
        html.Append("</style></head><body class=\"cv ").Append(edit ? "edit" : "print").Append(page.Thermal ? " thermal" : "").Append("\">")
            .Append("<div class=\"paper\"><div class=\"sheet\">");

        if (edit)
        {
            for (var i = 0; i < t.Elements.Count; i++)
            {
                var e = t.Elements[i];
                if (!e.Hidden) html.Append(Element(e, data, i, 0, edit, page));
            }
        }
        else Flow(html, t, data, page);

        return html.Append("</div></div></body></html>").ToString();
    }

    /// <summary>
    /// The printed layout: the page is cut into zones at each table. A zone keeps its elements where they were placed; the
    /// table after it flows (as long as its list, at least as tall as its box), so the next zone starts under the table.
    /// An element belongs to the zone after a table when it starts below the table's box.
    /// </summary>
    private static void Flow(StringBuilder html, CanvasTemplate t, CanvasData data, CanvasPage page)
    {
        var order = t.Elements.Select((e, i) => (e, i)).Where(x => !x.e.Hidden && !(x.e.Type == ElementType.PageNumber && !page.Thermal)).ToList();
        var tables = order.Where(x => x.e.Type == ElementType.Table).OrderBy(x => x.e.Y).ToList();
        var others = order.Where(x => x.e.Type != ElementType.Table).ToList();
        int ZoneOf(CanvasElement e) => tables.Count(x => x.e.Y + x.e.H <= e.Y + 0.01m);
        for (var z = 0; z <= tables.Count; z++)
        {
            var start = z == 0 ? 0 : tables[z - 1].e.Y + tables[z - 1].e.H;
            var members = others.Where(x => ZoneOf(x.e) == z).ToList();
            decimal height;
            if (z < tables.Count) height = tables[z].e.Y - start;
            else if (page.Thermal) height = members.Count == 0 ? 0 : members.Max(x => x.e.Y + x.e.H) - start;
            else height = page.ContentHeight - start - 0.5m;   // a hair short, so a full page never spills onto a blank one
            var last = z == tables.Count;
            html.Append("<div class=\"zone").Append(last ? " last" : "").Append("\" style=\"height:").Append(Mm(Math.Max(0, height))).Append("\">");
            foreach (var (e, i) in members) html.Append(Element(e, data, i, start, false, page));
            html.Append("</div>");
            if (z < tables.Count)
            {
                var (te, ti) = tables[z];
                html.Append("<div class=\"flow\" style=\"margin-left:").Append(Mm(te.X)).Append(";width:").Append(Mm(te.W)).Append(";min-height:")
                    .Append(Mm(te.H)).Append(";z-index:").Append(ti + 1).Append(";opacity:").Append(Num(Style(te).Opacity / 100m)).Append("\">")
                    .Append(Table(te, data, false)).Append("</div>");
            }
        }
    }

    private static ElementStyle Style(CanvasElement e) => e.Style ?? new ElementStyle();

    private static string Element(CanvasElement e, CanvasData data, int index, decimal yOffset, bool edit, CanvasPage page)
    {
        var s = Style(e);
        var css = new StringBuilder()
            .Append("left:").Append(Mm(e.X)).Append(";top:").Append(Mm(e.Y - yOffset)).Append(";width:").Append(Mm(e.W))
            .Append(";height:").Append(Mm(e.H)).Append(";z-index:").Append(index + 1).Append(';');
        if (e.Rotation != 0) css.Append("transform:rotate(").Append(Num(e.Rotation)).Append("deg);");
        if (s.Opacity < 100) css.Append("opacity:").Append(Num(s.Opacity / 100m)).Append(';');
        var open = $"<div class=\"e e-{e.Type.ToString().ToLowerInvariant()}\" data-id=\"{e.Id}\" style=\"";
        switch (e.Type)
        {
            case ElementType.Text:
            case ElementType.PageNumber:
            {
                var text = e.Type == ElementType.PageNumber
                    ? (e.Text ?? "Page {page} of {pages}").Replace("{page}", "1").Replace("{pages}", "1")
                    : CanvasText.Fill(e.Text, data);
                AppendBox(css, s, true);
                return $"{open}{css}\"{Dir(s.Dir)}><div class=\"tx\" style=\"text-align:{AlignCss(s.Align)}\">{H(text)}</div></div>";
            }
            case ElementType.Signature:
            {
                AppendFont(css, s);
                css.Append("display:flex;flex-direction:column;justify-content:flex-end;");
                var line = s.BorderWidth > 0 ? s.BorderWidth : 0.75m;
                return $"{open}{css}\"{Dir(s.Dir)}><div class=\"tx\" style=\"text-align:{AlignCss(s.Align)};border-top:{Pt(line)} {Stroke(s.BorderStyle)} {s.BorderColor};padding-top:1mm\">{H(CanvasText.Fill(e.Text, data))}</div></div>";
            }
            case ElementType.Rect:
            case ElementType.Ellipse:
                AppendBorder(css, s);
                css.Append("background:").Append(s.Fill ?? "transparent").Append(';');
                css.Append("border-radius:").Append(e.Type == ElementType.Ellipse ? "50%" : Mm(s.Radius)).Append(';');
                return $"{open}{css}\"></div>";
            case ElementType.Line:
            {
                var w = s.BorderWidth > 0 ? s.BorderWidth : 1m;
                return $"{open}{css}\"><i style=\"border-top:{Pt(w)} {Stroke(s.BorderStyle)} {s.BorderColor}\"></i></div>";
            }
            case ElementType.Image:
            {
                AppendBorder(css, s);
                css.Append("border-radius:").Append(Mm(s.Radius)).Append(";overflow:hidden;");
                var src = e.Image?.Src == "logo" ? data.LogoDataUrl : e.Image?.Src;
                if (src is null)
                    return edit ? $"{open}{css}\"><span class=\"ph\">{(e.Image?.Src == "logo" ? "Logo" : "Image")}</span></div>" : $"{open}{css}\"></div>";
                var fit = e.Image?.Fit switch { ImageFit.Cover => "cover", ImageFit.Fill => "fill", _ => "contain" };
                return $"{open}{css}\"><img src=\"{H(src)}\" alt=\"\" style=\"object-fit:{fit}\"></div>";
            }
            case ElementType.Barcode:
            {
                var c = e.Code ?? new CodeSettings();
                var value = CanvasText.Fill(e.Text, data);
                return $"{open}{css}\"><img src=\"{Barcodes.Svg(value, c.Format, c.ShowText, c.Foreground, c.Background)}\" alt=\"\" style=\"object-fit:fill\"></div>";
            }
            case ElementType.Qr:
            {
                var c = e.Code ?? new CodeSettings();
                var value = CanvasText.Fill(e.Text, data);
                if (value.Length == 0) value = " ";
                return $"{open}{css}\"><img src=\"{Qr(value, c)}\" alt=\"\" style=\"object-fit:contain\"></div>";
            }
            case ElementType.Table:
                css.Append("overflow:hidden;");
                return $"{open}{css}\">{Table(e, data, edit)}</div>";
            default:
                return "";
        }
    }

    /// <summary>A table: one row per entry of its list; headings in English with the Urdu under them when asked.</summary>
    private static string Table(CanvasElement e, CanvasData data, bool edit)
    {
        var t = e.Table!;
        var total = t.Columns.Sum(c => c.Width);
        var sb = new StringBuilder("<table class=\"tb\" data-tb=\"").Append(e.Id).Append("\"><colgroup>");
        foreach (var c in t.Columns) sb.Append("<col style=\"width:").Append(Num(c.Width / total * 100)).Append("%\">");
        sb.Append("</colgroup><thead><tr>");
        foreach (var c in t.Columns)
        {
            sb.Append("<th style=\"text-align:").Append(AlignCss(c.Align)).Append("\">").Append(H(c.Header));
            if (t.ShowHeaderUr && c.HeaderUr is { Length: > 0 }) sb.Append("<span class=\"hu\" dir=\"rtl\" lang=\"ur\">").Append(H(c.HeaderUr)).Append("</span>");
            sb.Append("</th>");
        }
        sb.Append("</tr></thead><tbody>");
        var rows = data.Lists.TryGetValue(t.Source, out var list) ? list : [];
        foreach (var row in rows)
        {
            sb.Append("<tr>");
            foreach (var c in t.Columns)
            {
                var value = CanvasText.Format(CanvasText.Fill(c.Value, data, row), c.Format);
                sb.Append("<td style=\"text-align:").Append(AlignCss(c.Align)).Append('"').Append(Dir(c.Dir));
                if (c.Dir == TextDirection.Rtl) sb.Append(" class=\"ur\"");
                sb.Append('>').Append(H(value)).Append("</td>");
            }
            sb.Append("</tr>");
        }
        return sb.Append("</tbody></table>").ToString();
    }

    private static string TableCss(CanvasElement e)
    {
        var t = e.Table!;
        var sel = $"[data-tb=\"{e.Id}\"]";
        var line = $"{Pt(t.BorderWidth)} solid {t.BorderColor}";
        var sb = new StringBuilder()
            .Append(sel).Append("{font-size:").Append(Pt(t.BodySize)).Append(";color:").Append(t.BodyColor).Append(";")
            .Append(t.Borders == TableBorders.Outer || t.Borders == TableBorders.Grid ? $"border:{line};" : "").Append("}\n")
            .Append(sel).Append(" th{background:").Append(t.HeaderBackground).Append(";color:").Append(t.HeaderColor).Append(";font-size:").Append(Pt(t.HeaderSize))
            .Append(";font-weight:").Append(t.HeaderBold ? 700 : 400).Append(";padding:").Append(Mm(t.Padding)).Append("}\n")
            .Append(sel).Append(" td{padding:").Append(Mm(t.Padding)).Append("}\n");
        if (t.Borders == TableBorders.Grid) sb.Append(sel).Append(" th,").Append(sel).Append(" td{border:").Append(line).Append("}\n");
        if (t.Borders == TableBorders.Rows) sb.Append(sel).Append(" td{border-bottom:").Append(line).Append("}\n");
        if (t.StripeColor is { } stripe) sb.Append(sel).Append(" tbody tr:nth-child(even) td{background:").Append(stripe).Append("}\n");
        return sb.ToString();
    }

    private static string Qr(string value, CodeSettings c)
    {
        var level = c.Level switch { QrLevel.L => QRCodeGenerator.ECCLevel.L, QrLevel.Q => QRCodeGenerator.ECCLevel.Q, QrLevel.H => QRCodeGenerator.ECCLevel.H, _ => QRCodeGenerator.ECCLevel.M };
        using var gen = new QRCodeGenerator();
        using var code = gen.CreateQrCode(value, level);
        var svg = new SvgQRCode(code).GetGraphic(4, c.Foreground, c.Background, true, SvgQRCode.SizingMode.ViewBoxAttribute);
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
    }

    private static void AppendFont(StringBuilder css, ElementStyle s)
    {
        css.Append("font-family:").Append(FontStack(s.Font)).Append(";font-size:").Append(Pt(s.FontSize)).Append(";font-weight:").Append(s.Bold ? 700 : 400)
            .Append(";color:").Append(s.Color).Append(";line-height:").Append(Num(s.LineHeight)).Append(';');
        if (s.Italic) css.Append("font-style:italic;");
        if (s.Underline) css.Append("text-decoration:underline;");
        if (s.LetterSpacing != 0) css.Append("letter-spacing:").Append(Pt(s.LetterSpacing)).Append(';');
    }

    private static void AppendBorder(StringBuilder css, ElementStyle s)
    {
        if (s.BorderWidth > 0) css.Append("border:").Append(Pt(s.BorderWidth)).Append(' ').Append(Stroke(s.BorderStyle)).Append(' ').Append(s.BorderColor).Append(';');
    }

    private static void AppendBox(StringBuilder css, ElementStyle s, bool text)
    {
        if (text) AppendFont(css, s);
        AppendBorder(css, s);
        css.Append("display:flex;flex-direction:column;justify-content:")
            .Append(s.VAlign switch { VerticalAlign.Middle => "center", VerticalAlign.Bottom => "flex-end", _ => "flex-start" }).Append(';');
        if (s.Background is { } bg) css.Append("background:").Append(bg).Append(';');
        if (s.Padding > 0) css.Append("padding:").Append(Mm(s.Padding)).Append(';');
        if (s.Radius > 0) css.Append("border-radius:").Append(Mm(s.Radius)).Append(';');
    }

    public static string FontStack(CanvasFont font) => font switch
    {
        CanvasFont.Serif => "Georgia, Cambria, 'Times New Roman', serif",
        CanvasFont.Mono => "Consolas, 'Courier New', monospace",
        CanvasFont.Narrow => "'Arial Narrow', 'Roboto Condensed', Arial, sans-serif",
        CanvasFont.Urdu => "'Noto Nastaliq Urdu', serif",
        CanvasFont.Arabic => "'Noto Naskh Arabic', 'Segoe UI', 'Traditional Arabic', Arial, sans-serif",
        _ => "'Segoe UI', Arial, Helvetica, sans-serif",
    };

    private static string Css(CanvasTemplate t, List<CanvasElement> visible, bool edit, string assetBase)
    {
        var p = t.Page;
        var pageRule = p.Thermal
            ? $"@page {{ size: {Mm(p.Width)} {Mm(p.Height)}; margin: 0; }}"
            : $"@page {{ size: {Mm(p.Width)} {Mm(p.Height)}; margin: {Mm(p.MarginTop)} {Mm(p.MarginRight)} {Mm(p.MarginBottom)} {Mm(p.MarginLeft)};{PageNumberBox(t, visible)} }}";
        var padding = $"{Mm(p.MarginTop)} {Mm(p.MarginRight)} {Mm(p.MarginBottom)} {Mm(p.MarginLeft)}";
        return $$"""
        @font-face { font-family: 'Noto Nastaliq Urdu'; src: url('{{assetBase}}fonts/NotoNastaliqUrdu.ttf') format('truetype'); font-display: block; }
        {{pageRule}}
        * { box-sizing: border-box; }
        html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { margin: 0; font-family: {{FontStack(CanvasFont.Sans)}}; color: #1F2A2A; }
        .paper { position: relative; background: #fff; }
        .sheet { position: relative; width: {{Mm(p.ContentWidth)}}; }
        .edit .sheet { height: {{Mm(p.ContentHeight)}}; }
        .e { position: absolute; }
        .tx { white-space: pre-wrap; overflow-wrap: anywhere; width: 100%; }
        [dir="rtl"] .tx, .ur { unicode-bidi: isolate; }
        .e-line i { position: absolute; left: 0; right: 0; top: 50%; transform: translateY(-50%); }
        .e img { display: block; width: 100%; height: 100%; }
        .ph { display: flex; width: 100%; height: 100%; align-items: center; justify-content: center; border: 1px dashed #9AA19E; color: #9AA19E; font-size: 9pt; }
        .zone { position: relative; }
        .zone.last { break-inside: avoid; }
        .flow { position: relative; }
        table.tb { width: 100%; border-collapse: collapse; table-layout: fixed; }
        .tb th, .tb td { vertical-align: top; overflow-wrap: anywhere; }
        .tb thead { display: table-header-group; }
        .tb tr { break-inside: avoid; }
        .tb .hu { display: block; font-family: 'Noto Nastaliq Urdu', serif; font-weight: 400; line-height: 1.8; }
        .tb td.ur { font-family: 'Noto Nastaliq Urdu', serif; line-height: 1.8; }
        @media screen {
          .paper { width: {{Mm(p.Width)}}; padding: {{padding}}; min-height: {{Mm(p.Height)}}; }
          .edit .paper { height: {{Mm(p.Height)}}; overflow: hidden; }
        }
        @media print {
          .paper { padding: {{(p.Thermal ? padding : "0")}}; }
        }
        """;
    }

    /// <summary>Page numbers print in the page margin (top or bottom; left, centre or right) where the element sits.</summary>
    private static string PageNumberBox(CanvasTemplate t, List<CanvasElement> visible)
    {
        var e = visible.FirstOrDefault(x => x.Type == ElementType.PageNumber);
        if (e is null) return "";
        var p = t.Page;
        var cx = e.X + e.W / 2;
        var side = cx < p.ContentWidth / 3 ? "left" : cx > p.ContentWidth * 2 / 3 ? "right" : "center";
        var edge = e.Y + e.H / 2 < p.ContentHeight / 2 ? "top" : "bottom";
        var s = Style(e);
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
        return $" @{edge}-{side} {{ content: {string.Join(" ", parts)}; font-family: {FontStack(s.Font)}; font-size: {Pt(s.FontSize)}; color: {s.Color}; }}";
    }

    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Dir(TextDirection d) => d switch { TextDirection.Rtl => " dir=\"rtl\"", TextDirection.Ltr => " dir=\"ltr\"", _ => " dir=\"auto\"" };

    private static string AlignCss(TextAlign a) => a switch { TextAlign.Center => "center", TextAlign.Right => "right", TextAlign.Justify => "justify", _ => "left" };

    private static string Stroke(StrokeStyle s) => s switch { StrokeStyle.Dashed => "dashed", StrokeStyle.Dotted => "dotted", _ => "solid" };

    private static string Num(decimal v) => Math.Round(v, 3).ToString("0.###", Inv);
    private static string Mm(decimal v) => Num(v) + "mm";
    private static string Pt(decimal v) => Num(v) + "pt";
}
