using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Common;

namespace EAS.PropertyERP.Modules.Printing.Canvas;

public enum PageFormat { A4 = 1, A5 = 2, Thermal80 = 3, Thermal58 = 4, Custom = 5 }
public enum PageOrientation { Portrait = 1, Landscape = 2 }
/// <summary>The kind of document a template is for: it decides the sample data (and, later, the runtime data) it is drawn with.</summary>
public enum CanvasDocType { SaleInvoice = 1, Voucher = 2, Letterhead = 3 }
public enum ElementType { Text = 1, Rect = 2, Ellipse = 3, Line = 4, Image = 5, Barcode = 6, Qr = 7, Table = 8, PageNumber = 9, Signature = 10 }
public enum TextAlign { Left = 1, Center = 2, Right = 3, Justify = 4 }
public enum VerticalAlign { Top = 1, Middle = 2, Bottom = 3 }
public enum TextDirection { Auto = 1, Ltr = 2, Rtl = 3 }
public enum CanvasFont { Sans = 1, Serif = 2, Mono = 3, Narrow = 4, Urdu = 5, Arabic = 6 }
public enum StrokeStyle { Solid = 1, Dashed = 2, Dotted = 3 }
public enum ImageFit { Contain = 1, Cover = 2, Fill = 3 }
public enum BarcodeFormat { Code128 = 1, Ean13 = 2 }
public enum QrLevel { L = 1, M = 2, Q = 3, H = 4 }
public enum TableBorders { Grid = 1, Rows = 2, Outer = 3, None = 4 }
public enum ValueFormat { Text = 1, Number = 2, Money = 3, Qty = 4 }

/// <summary>
/// The sheet (mm). Width / Height are the whole sheet; elements sit inside the margins, measured from the top-left of the
/// printable area. On a thermal roll Height is only the length designed on; the printed roll is as long as its content.
/// </summary>
public sealed record CanvasPage(
    PageFormat Format, PageOrientation Orientation, decimal Width, decimal Height,
    decimal MarginTop, decimal MarginRight, decimal MarginBottom, decimal MarginLeft)
{
    [JsonIgnore] public decimal ContentWidth => Width - MarginLeft - MarginRight;
    [JsonIgnore] public decimal ContentHeight => Height - MarginTop - MarginBottom;
    [JsonIgnore] public bool Thermal => Format is PageFormat.Thermal80 or PageFormat.Thermal58;
}

/// <summary>How an element looks. Font sizes in pt; lengths in mm; border width in pt; opacity in %.</summary>
public sealed record ElementStyle(
    CanvasFont Font = CanvasFont.Sans, decimal FontSize = 10, bool Bold = false, bool Italic = false, bool Underline = false,
    string Color = "#1F2A2A", string? Background = null, TextAlign Align = TextAlign.Left, VerticalAlign VAlign = VerticalAlign.Top,
    TextDirection Dir = TextDirection.Auto, decimal LineHeight = 1.3m, decimal LetterSpacing = 0, decimal Padding = 0,
    decimal BorderWidth = 0, string BorderColor = "#1F2A2A", StrokeStyle BorderStyle = StrokeStyle.Solid, decimal Radius = 0,
    string? Fill = null, int Opacity = 100);

/// <summary>A barcode or QR: its format, the words under a barcode, the QR's error correction and the two colours.</summary>
public sealed record CodeSettings(
    BarcodeFormat Format = BarcodeFormat.Code128, bool ShowText = true, QrLevel Level = QrLevel.M, string Foreground = "#000000", string Background = "#FFFFFF");

/// <summary>An image: <c>logo</c> = the company logo, else an uploaded image (a data URL).</summary>
public sealed record ImageSettings(string? Src, ImageFit Fit = ImageFit.Contain);

/// <summary>
/// One column of a table: its heading (English, and Urdu under it), what each row shows (a text with placeholders such as
/// <c>{{qty}} {{unit}}</c>), its width in mm, alignment, number format and direction.
/// </summary>
public sealed record TableColumn(
    string Id, string Header, string? HeaderUr, string Value, decimal Width, TextAlign Align = TextAlign.Left,
    ValueFormat Format = ValueFormat.Text, TextDirection Dir = TextDirection.Auto);

/// <summary>
/// A table repeats its row for every entry of a list in the data (<paramref name="Source"/>: <c>items</c>, <c>lines</c>…).
/// On the page it grows with the list: what is under it moves down, and it carries on to the next page with its heading.
/// </summary>
public sealed record TableSettings(
    string Source, IReadOnlyList<TableColumn> Columns, string HeaderBackground = "#0F4C4C", string HeaderColor = "#FFFFFF",
    decimal HeaderSize = 8.5m, bool HeaderBold = true, bool ShowHeaderUr = false, decimal BodySize = 9, string BodyColor = "#1F2A2A",
    string? StripeColor = null, TableBorders Borders = TableBorders.Rows, string BorderColor = "#D9D6CE", decimal BorderWidth = 0.75m,
    decimal Padding = 1.2m);

/// <summary>
/// One thing on the page, on its own: where it is (mm), its size, turn, layer (its place in the list), whether it is locked
/// or hidden, an optional group, its text (placeholders such as <c>{{doc.number}}</c> are filled from the data) and its look.
/// </summary>
public sealed record CanvasElement(
    string Id, ElementType Type, string? Name, decimal X, decimal Y, decimal W, decimal H, decimal Rotation, bool Locked, bool Hidden,
    string? Group, string? Text, ElementStyle? Style, ImageSettings? Image = null, CodeSettings? Code = null, TableSettings? Table = null);

/// <summary>
/// A print template drawn freely on the page (module 01d document designer): the sheet, then every element. The data it is
/// drawn with is kept apart (<see cref="CanvasData"/>): template + data = the document.
/// <paramref name="Starter"/> is the ready design it began from (Reset goes back to it).
/// </summary>
public sealed record CanvasTemplate(int Version, CanvasDocType Doc, string Starter, CanvasPage Page, IReadOnlyList<CanvasElement> Elements);

/// <summary>Reading, writing and checking templates.</summary>
public static partial class CanvasTemplates
{
    public const int CurrentVersion = 1;
    public const int MaxElements = 300;
    public const int MaxText = 4000;
    public const int MaxColumns = 20;
    public const int MaxImageChars = 900_000;   // ~650 KB of image
    public const int MaxImagesChars = 3_000_000;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The sheet of a named format (Custom keeps the size it is given).</summary>
    public static CanvasPage Page(PageFormat format, PageOrientation orientation = PageOrientation.Portrait, decimal? width = null, decimal? height = null)
    {
        var (w, h, m) = format switch
        {
            PageFormat.A5 => (148m, 210m, 8m),
            PageFormat.Thermal80 => (80m, 200m, 2m),
            PageFormat.Thermal58 => (58m, 160m, 2m),
            PageFormat.Custom => (width ?? 210m, height ?? 297m, 10m),
            _ => (210m, 297m, 10m),
        };
        if (orientation == PageOrientation.Landscape && format is not (PageFormat.Thermal80 or PageFormat.Thermal58)) (w, h) = (h, w);
        return new CanvasPage(format, format is PageFormat.Thermal80 or PageFormat.Thermal58 ? PageOrientation.Portrait : orientation, w, h, m, m, m, m);
    }

    public static string Write(CanvasTemplate t) => JsonSerializer.Serialize(t, Json);

    /// <summary>A stored template; anything unreadable (an older kind of template) comes back as a blank A4 page.</summary>
    public static CanvasTemplate Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return CanvasStarters.Build("Blank", PageFormat.A4);
        try
        {
            var t = JsonSerializer.Deserialize<CanvasTemplate>(json, Json);
            return t is { Version: > 0, Page: not null, Elements: not null } ? Validate(t) : CanvasStarters.Build("Blank", PageFormat.A4);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ProblemException or ArgumentException)
        {
            return CanvasStarters.Build("Blank", PageFormat.A4);
        }
    }

    /// <summary>
    /// Checks a template before it is saved or drawn: known values, ids unique, sizes and colours sane. Positions are kept
    /// inside the page (clamped, not refused) so a format change never loses an element. Throws a 400 with what to fix.
    /// </summary>
    public static CanvasTemplate Validate(CanvasTemplate t)
    {
        if (t is null) throw Invalid("Send a template.");
        if (!Enum.IsDefined(t.Doc)) throw Invalid("Choose what the template is for.");
        var p = t.Page ?? throw Invalid("Send the page size.");
        if (!Enum.IsDefined(p.Format) || !Enum.IsDefined(p.Orientation)) throw Invalid("Choose a page format.");
        var page = p.Format == PageFormat.Custom
            ? p with { Width = Clamp(p.Width, 40, 1000), Height = Clamp(p.Height, 40, 2000) }
            : Page(p.Format, p.Orientation) with { Height = p.Thermal ? Clamp(p.Height, 60, 2000) : Page(p.Format, p.Orientation).Height };
        page = page with
        {
            MarginTop = Clamp(p.MarginTop, 0, 40), MarginRight = Clamp(p.MarginRight, 0, 40),
            MarginBottom = Clamp(p.MarginBottom, 0, 40), MarginLeft = Clamp(p.MarginLeft, 0, 40),
        };
        if (page.ContentWidth < 20 || page.ContentHeight < 20) throw Invalid("The margins leave too little room on the page.");

        var elements = t.Elements ?? [];
        if (elements.Count > MaxElements) throw Invalid($"A template holds at most {MaxElements} elements.");
        var ids = new HashSet<string>();
        var images = 0;
        var clean = new List<CanvasElement>(elements.Count);
        foreach (var e in elements)
        {
            if (e is null || string.IsNullOrWhiteSpace(e.Id) || e.Id.Length > 24 || !IdPattern().IsMatch(e.Id))
                throw Invalid("Every element needs an id of letters, digits, - or _.");
            if (!ids.Add(e.Id)) throw Invalid($"Two elements share the id \"{e.Id}\".");
            if (!Enum.IsDefined(e.Type)) throw Invalid("An element has an unknown type.");
            if (e.Text is { Length: > MaxText }) throw Invalid($"An element's text is at most {MaxText} characters.");
            var w = Clamp(e.W, 0.2m, page.ContentWidth);
            var h = Clamp(e.H, e.Type == ElementType.Line ? 0 : 0.2m, page.ContentHeight);
            var x = Clamp(e.X, 0, page.ContentWidth - w);
            var y = Clamp(e.Y, 0, page.ContentHeight - h);
            var style = Style(e.Style ?? new ElementStyle());
            var image = e.Image;
            if (e.Type == ElementType.Image)
            {
                image ??= new ImageSettings("logo");
                if (!Enum.IsDefined(image.Fit)) image = image with { Fit = ImageFit.Contain };
                if (image.Src is { } src && src != "logo")
                {
                    if (src.Length > MaxImageChars) throw Invalid("An image is at most about 650 KB. Use a smaller picture.");
                    if (!ImagePattern().IsMatch(src)) throw Invalid("An image must be a PNG, JPEG, WebP or GIF picture.");
                    images += src.Length;
                }
            }
            var code = e.Type is ElementType.Barcode or ElementType.Qr ? Code(e.Code ?? new CodeSettings()) : null;
            var table = e.Type == ElementType.Table ? Table(e.Table) : null;
            clean.Add(e with
            {
                Name = e.Name is { Length: > 60 } ? e.Name[..60] : e.Name, X = R(x), Y = R(y), W = R(w), H = R(h),
                Rotation = Clamp(e.Rotation, -180, 180), Group = e.Group is { Length: > 24 } ? e.Group[..24] : e.Group,
                Style = style, Image = e.Type == ElementType.Image ? image : null, Code = code, Table = table,
            });
        }
        if (images > MaxImagesChars) throw Invalid("The pictures in this template are too big together. Use smaller ones.");
        var starter = t.Starter is { Length: > 0 and <= 30 } ? t.Starter : "Blank";
        return t with { Version = CurrentVersion, Starter = starter, Page = page, Elements = clean };
    }

    private static ElementStyle Style(ElementStyle s) => s with
    {
        Font = Enum.IsDefined(s.Font) ? s.Font : CanvasFont.Sans, FontSize = Clamp(s.FontSize, 4, 120),
        Color = Color(s.Color, "#1F2A2A")!, Background = Color(s.Background, null),
        Align = Enum.IsDefined(s.Align) ? s.Align : TextAlign.Left, VAlign = Enum.IsDefined(s.VAlign) ? s.VAlign : VerticalAlign.Top,
        Dir = Enum.IsDefined(s.Dir) ? s.Dir : TextDirection.Auto, LineHeight = Clamp(s.LineHeight, 0.8m, 3),
        LetterSpacing = Clamp(s.LetterSpacing, -2, 20), Padding = Clamp(s.Padding, 0, 20), BorderWidth = Clamp(s.BorderWidth, 0, 12),
        BorderColor = Color(s.BorderColor, "#1F2A2A")!, BorderStyle = Enum.IsDefined(s.BorderStyle) ? s.BorderStyle : StrokeStyle.Solid,
        Radius = Clamp(s.Radius, 0, 100), Fill = Color(s.Fill, null), Opacity = (int)Clamp(s.Opacity, 0, 100),
    };

    private static CodeSettings Code(CodeSettings c) => c with
    {
        Format = Enum.IsDefined(c.Format) ? c.Format : BarcodeFormat.Code128, Level = Enum.IsDefined(c.Level) ? c.Level : QrLevel.M,
        Foreground = Color(c.Foreground, "#000000")!, Background = Color(c.Background, "#FFFFFF")!,
    };

    private static TableSettings Table(TableSettings? t)
    {
        if (t is null || t.Columns is null || t.Columns.Count == 0) throw Invalid("A table needs at least one column.");
        if (t.Columns.Count > MaxColumns) throw Invalid($"A table has at most {MaxColumns} columns.");
        if (string.IsNullOrWhiteSpace(t.Source) || !IdPattern().IsMatch(t.Source)) throw Invalid("Choose the list a table repeats.");
        var ids = new HashSet<string>();
        var columns = t.Columns.Select(c =>
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Id) || c.Id.Length > 24 || !ids.Add(c.Id)) throw Invalid("Every table column needs its own id.");
            if ((c.Header?.Length ?? 0) > 80 || (c.HeaderUr?.Length ?? 0) > 80 || (c.Value?.Length ?? 0) > 300) throw Invalid("A table column's text is too long.");
            return c with
            {
                Header = c.Header ?? "", Value = c.Value ?? "", Width = R(Clamp(c.Width, 3, 1000)),
                Align = Enum.IsDefined(c.Align) ? c.Align : TextAlign.Left, Format = Enum.IsDefined(c.Format) ? c.Format : ValueFormat.Text,
                Dir = Enum.IsDefined(c.Dir) ? c.Dir : TextDirection.Auto,
            };
        }).ToList();
        return t with
        {
            Columns = columns, HeaderBackground = Color(t.HeaderBackground, "#0F4C4C")!, HeaderColor = Color(t.HeaderColor, "#FFFFFF")!,
            HeaderSize = Clamp(t.HeaderSize, 4, 40), BodySize = Clamp(t.BodySize, 4, 40), BodyColor = Color(t.BodyColor, "#1F2A2A")!,
            StripeColor = Color(t.StripeColor, null), Borders = Enum.IsDefined(t.Borders) ? t.Borders : TableBorders.Rows,
            BorderColor = Color(t.BorderColor, "#D9D6CE")!, BorderWidth = Clamp(t.BorderWidth, 0, 6), Padding = Clamp(t.Padding, 0, 10),
        };
    }

    /// <summary>A colour as #RRGGBB (upper case), "transparent" kept, empty = <paramref name="fallback"/>; anything else is refused.</summary>
    private static string? Color(string? value, string? fallback)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return fallback;
        if (v.Equals("transparent", StringComparison.OrdinalIgnoreCase)) return "transparent";
        if (!HexColor().IsMatch(v)) throw Invalid("A colour is a hex code like #0F4C4C.");
        return v.ToUpperInvariant();
    }

    public static decimal Clamp(decimal v, decimal min, decimal max) => Math.Min(Math.Max(v, min), max);
    private static decimal R(decimal v) => Math.Round(v, 2);

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PrintErrors.Invalid, message);

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^data:image/(png|jpeg|webp|gif);base64,[A-Za-z0-9+/=]+$")]
    private static partial Regex ImagePattern();
}
