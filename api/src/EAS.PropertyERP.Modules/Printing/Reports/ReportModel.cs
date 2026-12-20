using System.Text.Json.Serialization;
using EAS.PropertyERP.Core.Printing;

namespace EAS.PropertyERP.Modules.Printing.Reports;

public enum PageOrientation { Portrait = 1, Landscape = 2 }

/// <summary>The look a template prints with: lines, fills and fonts of its bands. Each element can still set its own.</summary>
public enum ReportTheme { Classic = 1, Modern = 2, Minimal = 3, Compact = 4 }

public enum ElementKind { Text = 1, Field = 2, Line = 3, Box = 4, Image = 5, Qr = 6, Barcode = 7, PageNumber = 8 }

/// <summary>A field's total over the rows: of its group (in a group total band) or of the whole list (anywhere else). Running = in the row, the total so far.</summary>
public enum Aggregate { None = 1, Sum = 2, Count = 3, Avg = 4, Min = 5, Max = 6, Running = 7 }

/// <summary>How a value prints. Auto = by the field's type (money, quantity, date…).</summary>
public enum FieldFormat { Auto = 1, Text = 2, Number = 3, Money = 4, Qty = 5, Date = 6, Words = 7, Upper = 8 }

/// <summary>What part of a date a group breaks on (a ledger by month).</summary>
public enum DatePart { None = 1, Day = 2, Month = 3, Year = 4 }

/// <summary>Theme = the template's theme font.</summary>
public enum ReportFont { Theme = 1, Sans = 2, Serif = 3, Mono = 4, Narrow = 5, Urdu = 6 }

public enum TextAlign { Left = 1, Center = 2, Right = 3, Justify = 4 }
public enum VerticalAlign { Top = 1, Middle = 2, Bottom = 3 }
public enum TextDirection { Auto = 1, Ltr = 2, Rtl = 3 }
public enum StrokeStyle { Solid = 1, Dashed = 2, Dotted = 3 }
public enum ImageFit { Contain = 1, Cover = 2, Fill = 3 }
public enum BarcodeFormat { Code128 = 1, Ean13 = 2 }

/// <summary>
/// One thing in a band, placed in mm from the band's top-left. Text = words typed (may hold <c>{{field}}</c>); Field = one value
/// of the data (<see cref="Field"/>: <c>doc.total</c>, <c>items.qty</c>) with its format, total and prefix; Line, Box, Image,
/// QR / barcode (value in <see cref="Text"/>), page number (<c>Page {page} of {pages}</c>; prints in the page's bottom margin).
/// Unset look (null font, size, colour) = the theme's.
/// </summary>
public sealed record ReportElement(
    string Id, ElementKind Type, decimal X, decimal Y, decimal W, decimal H,
    string? Text = null, string? Field = null, Aggregate Aggregate = Aggregate.None, FieldFormat Format = FieldFormat.Auto,
    string? DateFormat = null, int? Decimals = null, bool BlankZero = false, string? Prefix = null, string? Suffix = null, string? ShowIf = null,
    ReportFont Font = ReportFont.Theme, decimal? Size = null, bool Bold = false, bool Italic = false, bool Underline = false, string? Color = null,
    TextAlign Align = TextAlign.Left, VerticalAlign VAlign = VerticalAlign.Top, TextDirection Dir = TextDirection.Auto,
    string? Fill = null, decimal Border = 0, string? BorderColor = null, StrokeStyle BorderStyle = StrokeStyle.Solid, decimal Radius = 0,
    decimal Padding = 0, bool CanGrow = true, bool Vertical = false, string? Image = null, ImageFit Fit = ImageFit.Contain,
    BarcodeFormat Barcode = BarcodeFormat.Code128, bool ShowText = true);

/// <summary>
/// A strip of the page. It is at least <see cref="Height"/> tall and grows with text that needs more room;
/// <see cref="Shrink"/> = only as tall as what it shows (empty = gone).
/// </summary>
public sealed record ReportBand(decimal Height, IReadOnlyList<ReportElement> Elements, bool Shrink = false, string? Fill = null)
{
    public static ReportBand Empty(decimal height = 0) => new(height, []);
}

/// <summary>A break in a list on a field (a party, a month): a band before each group and a band after it (its totals).</summary>
public sealed record ReportGroup(string Id, string Field, DatePart DatePart, ReportBand Head, ReportBand Foot);

/// <summary>
/// A list of the data (invoice items, ledger entries): its column headings (repeated on every page), the row band drawn for
/// each entry, and up to two groups.
/// </summary>
public sealed record ReportSection(string Id, string List, ReportBand Headings, ReportBand Row, IReadOnlyList<ReportGroup> Groups, bool RepeatHeadings = true);

/// <summary>
/// One template of a report: its paper, theme and bands — top (once), the lists, bottom (once, after the lists) and the page
/// footer (every page). Only an <see cref="Active"/> template with something on it prints.
/// </summary>
public sealed record ReportTemplate(
    string Id, string Name, bool Active, bool IsDefault, PaperSize Paper, PageOrientation Orientation, decimal Margin, ReportTheme Theme,
    string Accent, bool Letterhead, ReportBand Top, IReadOnlyList<ReportSection> Sections, ReportBand Bottom, ReportBand Footer)
{
    [JsonIgnore] public bool Thermal => Paper is PaperSize.Thermal80 or PaperSize.Thermal58;

    /// <summary>Nothing placed on it: never printed (no blank paper).</summary>
    [JsonIgnore]
    public bool IsEmpty => Top.Elements.Count + Bottom.Elements.Count + Footer.Elements.Count +
        Sections.Sum(s => s.Headings.Elements.Count + s.Row.Elements.Count + s.Groups.Sum(g => g.Head.Elements.Count + g.Foot.Elements.Count)) == 0;

    public IEnumerable<ReportBand> Bands()
    {
        yield return Top;
        foreach (var s in Sections)
        {
            yield return s.Headings;
            foreach (var g in s.Groups) yield return g.Head;
            yield return s.Row;
            foreach (var g in s.Groups) yield return g.Foot;
        }
        yield return Bottom;
        yield return Footer;
    }
}

/// <summary>A value typed when printing, for what the data does not have ("Gate pass no."): <c>{{ask.key}}</c>.</summary>
public sealed record ReportPrompt(string Key, string Label);

/// <summary>A report: the data it is built on (<see cref="Source"/>) and its templates (A4, A5, receipt…), one of them the default.</summary>
public sealed record ReportPack(int Version, string Source, IReadOnlyList<ReportTemplate> Templates, IReadOnlyList<ReportPrompt>? Prompts = null);

public enum WatermarkKind { None = 1, Text = 2, Logo = 3 }

/// <summary>A faint mark behind every page (A4 / A5): a word or the logo. Opacity and size in % (size of the page width), angle in degrees.</summary>
public sealed record Watermark(WatermarkKind Kind, string? Text = null, int Opacity = 8, int Size = 60, int Angle = -30);

/// <summary>
/// The company's letterhead, designed once on A4 (190 mm wide): the header on the first page, the footer on every page and
/// the watermark. Any A4 / A5 template switches it on; on A5 it is scaled down to fit.
/// </summary>
public sealed record LetterheadDesign(int Version, ReportBand Header, ReportBand Footer, Watermark Watermark)
{
    public const decimal DesignWidth = 190;
}
