using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Common;

namespace EAS.PropertyERP.Modules.Printing;

public enum DesignPreset { Classic = 1, Modern = 2, Minimal = 3, Blank = 4 }
public enum DesignRadius { None = 1, Small = 2, Round = 3 }
public enum DesignBorder { None = 1, Thin = 2, Thick = 3 }
public enum TableStyle { Grid = 1, Rows = 2, Zebra = 3 }
public enum DesignFont { Sans = 1, Serif = 2, Narrow = 3 }
public enum TextSize { Small = 1, Normal = 2, Large = 3 }
/// <summary>Auto: the ready design's letterhead. Custom: the elements placed by hand in the letterhead designer.</summary>
public enum HeaderMode { Auto = 1, Custom = 2 }
public enum HeaderElementKind { Logo = 1, Name = 2, NameUr = 3, Tagline = 4, Address = 5, Contact = 6, Tax = 7, Branch = 8, Text = 9, Line = 10, Qr = 11 }
public enum ElementAlign { Left = 1, Center = 2, Right = 3 }

/// <summary>
/// One thing on a custom letterhead, placed in mm on an A4 sheet's printable width (190 mm; A5 is scaled down).
/// <paramref name="Size"/> is the font size in px; <paramref name="Accent"/> draws it in the theme colour;
/// <paramref name="Text"/> is a Text element's words or a QR's content.
/// </summary>
public sealed record HeaderElement(
    string Id, HeaderElementKind Kind, decimal X, decimal Y, decimal W, decimal H, int Size, ElementAlign Align, bool Bold, bool Accent, string? Text);

/// <summary>
/// One part of the page body as the designer left it: hidden, its text size (% of normal) and its place in the order.
/// The body itself keeps flowing (the item table grows with the lines); only these are changed.
/// </summary>
public sealed record BlockStyle(string Key, bool Hidden, int Scale, int Order);

/// <summary>Sizes on thermal rolls (px; the logo in mm high, 0 = no logo).</summary>
public sealed record ThermalDesign(int FontSize, int NameSize, int UrduSize, int LogoMm);

/// <summary>
/// How a printed document looks (module 01d print designer): a print template, started from a ready design (or Blank) and
/// adjusted on the page. A company keeps several; each document chooses one. The documents' own settings (paper, copies,
/// switches, watermark) sit on top of it.
/// </summary>
public sealed record PrintDesign(
    DesignPreset Preset, string Color, DesignRadius Radius, DesignBorder Border, TableStyle Table, DesignFont Font, TextSize FontSize,
    int NameSize, int UrduSize, bool HeaderLine, HeaderMode Header, decimal HeaderHeight, IReadOnlyList<HeaderElement> Elements, ThermalDesign Thermal,
    IReadOnlyList<BlockStyle>? Blocks = null);

/// <summary>The ready designs, their defaults (Reset), and the checks on a design before it is saved or previewed.</summary>
public static partial class PrintDesigns
{
    /// <summary>Printable width of an A4 sheet at 10 mm margins: the letterhead designer's canvas.</summary>
    public const decimal CanvasWidth = 190;
    public const int MaxElements = 24;
    private const int MaxText = 200;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static readonly IReadOnlyList<DesignPreset> Presets = [DesignPreset.Blank, DesignPreset.Classic, DesignPreset.Modern, DesignPreset.Minimal];

    /// <summary>The body's parts in their default order. Head, lines and summary always print.</summary>
    public static readonly IReadOnlyList<string> BlockKeys = ["head", "facts", "parties", "note", "lines", "summary", "words", "entered", "bank", "terms", "end", "foot"];
    public static readonly IReadOnlySet<string> FixedBlocks = new HashSet<string> { "head", "lines", "summary" };

    public static PrintDesign Default => Preset(DesignPreset.Classic);

    /// <summary>A ready design, as it ships. "Reset to default" goes back to this.</summary>
    public static PrintDesign Preset(DesignPreset preset) => preset switch
    {
        DesignPreset.Modern => new(preset, "#1E3A8A", DesignRadius.Round, DesignBorder.None, TableStyle.Zebra, DesignFont.Sans, TextSize.Normal,
            22, 22, false, HeaderMode.Auto, 30, ModernElements(), new ThermalDesign(11, 16, 16, 10)),
        DesignPreset.Blank => new(preset, "#1F2937", DesignRadius.Small, DesignBorder.Thin, TableStyle.Rows, DesignFont.Sans, TextSize.Normal,
            20, 18, false, HeaderMode.Custom, 30, [], new ThermalDesign(11, 15, 16, 10)),
        DesignPreset.Minimal => new(preset, "#1F2937", DesignRadius.None, DesignBorder.Thin, TableStyle.Rows, DesignFont.Serif, TextSize.Normal,
            20, 20, true, HeaderMode.Auto, 34, MinimalElements(), new ThermalDesign(11, 15, 16, 0)),
        _ => new(DesignPreset.Classic, "#0F4C4C", DesignRadius.Small, DesignBorder.Thin, TableStyle.Grid, DesignFont.Sans, TextSize.Normal,
            19, 20, true, HeaderMode.Auto, 32, ClassicElements(), new ThermalDesign(11, 15, 16, 10)),
    };

    private static HeaderElement E(string id, HeaderElementKind kind, decimal x, decimal y, decimal w, decimal h, int size,
        ElementAlign align = ElementAlign.Left, bool bold = false, bool accent = false, string? text = null) =>
        new(id, kind, x, y, w, h, size, align, bold, accent, text);

    private static List<HeaderElement> ClassicElements() =>
    [
        E("logo", HeaderElementKind.Logo, 0, 2, 30, 24, 0),
        E("name", HeaderElementKind.Name, 34, 1, 100, 9, 19, bold: true, accent: true),
        E("tag", HeaderElementKind.Tagline, 34, 10, 100, 5, 11),
        E("addr", HeaderElementKind.Address, 34, 15, 100, 5, 10),
        E("contact", HeaderElementKind.Contact, 34, 20, 100, 5, 10),
        E("tax", HeaderElementKind.Tax, 34, 25, 100, 5, 10),
        E("ur", HeaderElementKind.NameUr, 136, 3, 54, 14, 20, ElementAlign.Right, accent: true),
    ];

    private static List<HeaderElement> ModernElements() =>
    [
        E("name", HeaderElementKind.Name, 0, 1, 120, 10, 22, bold: true, accent: true),
        E("ur", HeaderElementKind.NameUr, 0, 11, 80, 12, 18, accent: true),
        E("tag", HeaderElementKind.Tagline, 0, 23, 120, 5, 11),
        E("logo", HeaderElementKind.Logo, 160, 1, 30, 20, 0),
        E("addr", HeaderElementKind.Address, 110, 21, 80, 4, 9, ElementAlign.Right),
        E("contact", HeaderElementKind.Contact, 110, 25, 80, 4, 9, ElementAlign.Right),
        E("line", HeaderElementKind.Line, 0, 29, 190, 1, 0),
    ];

    private static List<HeaderElement> MinimalElements() =>
    [
        E("logo", HeaderElementKind.Logo, 85, 0, 20, 10, 0),
        E("name", HeaderElementKind.Name, 20, 10, 150, 9, 20, ElementAlign.Center, bold: true),
        E("ur", HeaderElementKind.NameUr, 45, 18, 100, 9, 16, ElementAlign.Center),
        E("contact", HeaderElementKind.Contact, 10, 27, 170, 4, 9, ElementAlign.Center),
        E("tax", HeaderElementKind.Tax, 10, 30.5m, 170, 3.5m, 9, ElementAlign.Center),
    ];

    /// <summary>The saved design, or the default when nothing (or something unreadable) is saved.</summary>
    public static PrintDesign Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Default;
        try
        {
            var d = JsonSerializer.Deserialize<PrintDesign>(json, Json);
            return d is null ? Default : Validate(d);
        }
        catch (Exception e) when (e is JsonException or ProblemException or NotSupportedException)
        {
            return Default;
        }
    }

    public static string Write(PrintDesign design) => JsonSerializer.Serialize(design, Json);

    /// <summary>Checks a design (before saving, and the preview's unsaved one). Throws a 400 with what to fix.</summary>
    public static PrintDesign Validate(PrintDesign d)
    {
        if (d is null) throw Invalid("Send a design.");
        if (!Enum.IsDefined(d.Preset) || !Enum.IsDefined(d.Radius) || !Enum.IsDefined(d.Border) || !Enum.IsDefined(d.Table)
            || !Enum.IsDefined(d.Font) || !Enum.IsDefined(d.FontSize) || !Enum.IsDefined(d.Header))
            throw Invalid("Choose a value for every design option.");
        var color = (d.Color ?? "").Trim();
        if (!HexColor().IsMatch(color)) throw Invalid("The colour is a hex code like #0F4C4C.");
        Range(d.NameSize, 12, 40, "Company name size");
        Range(d.UrduSize, 12, 40, "Urdu name size");
        if (d.HeaderHeight is < 15 or > 70) throw Invalid("The letterhead is 15 to 70 mm high.");
        var t = d.Thermal ?? throw Invalid("Send the thermal sizes.");
        Range(t.FontSize, 8, 14, "Receipt text size");
        Range(t.NameSize, 10, 28, "Receipt name size");
        Range(t.UrduSize, 10, 32, "Receipt Urdu size");
        Range(t.LogoMm, 0, 30, "Receipt logo height");

        var elements = d.Elements ?? [];
        if (elements.Count > MaxElements) throw Invalid($"A letterhead holds at most {MaxElements} items.");
        var ids = new HashSet<string>();
        var clean = new List<HeaderElement>(elements.Count);
        foreach (var e in elements)
        {
            if (e is null || string.IsNullOrWhiteSpace(e.Id) || e.Id.Length > 20 || !ids.Add(e.Id)) throw Invalid("Every letterhead item needs its own id.");
            if (!Enum.IsDefined(e.Kind) || !Enum.IsDefined(e.Align)) throw Invalid("A letterhead item has an unknown type.");
            if (e.W < 1 || e.H < 0.5m || e.X < 0 || e.Y < 0 || e.X + e.W > CanvasWidth + 0.01m || e.Y + e.H > d.HeaderHeight + 0.01m)
                throw Invalid("Keep every letterhead item inside the letterhead.");
            if (e.Kind is not (HeaderElementKind.Logo or HeaderElementKind.Line or HeaderElementKind.Qr)) Range(e.Size, 6, 48, "Text size");
            var text = e.Text?.Trim();
            if (text is { Length: > MaxText }) throw Invalid($"A letterhead text is at most {MaxText} characters.");
            if (e.Kind == HeaderElementKind.Text && string.IsNullOrEmpty(text)) throw Invalid("Type the words of every text item, or remove it.");
            clean.Add(e with { X = Round(e.X), Y = Round(e.Y), W = Round(e.W), H = Round(e.H), Text = string.IsNullOrEmpty(text) ? null : text });
        }
        var blocks = new List<BlockStyle>();
        foreach (var b in d.Blocks ?? [])
        {
            if (b is null || !BlockKeys.Contains(b.Key)) throw Invalid("A part of the page is unknown.");
            if (blocks.Any(x => x.Key == b.Key)) throw Invalid("Each part of the page is set once.");
            Range(b.Scale, 70, 160, "Text size of a part");
            Range(b.Order, 0, 40, "Place of a part");
            blocks.Add(FixedBlocks.Contains(b.Key) ? b with { Hidden = false } : b);
        }
        return d with { Color = color.ToUpperInvariant(), HeaderHeight = Round(d.HeaderHeight), Elements = clean, Blocks = blocks.Count == 0 ? null : blocks };
    }

    private static decimal Round(decimal v) => Math.Round(v, 1, MidpointRounding.AwayFromZero);

    private static void Range(int v, int min, int max, string label)
    {
        if (v < min || v > max) throw Invalid($"{label} is {min} to {max}.");
    }

    internal static string Mm(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PrintErrors.Invalid, message);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}

public enum MarginSize { Small = 1, Normal = 2, Large = 3 }
public enum WatermarkKind { None = 1, Logo = 2, Text = 3 }

/// <summary>A faint mark behind the page (A4 / A5 only): the logo or a word ("PAID", "COPY"). Opacity and size in %, angle in degrees.</summary>
public sealed record WatermarkSetting(WatermarkKind Kind, string? Text, int Opacity, int Size, int Angle);

/// <summary>
/// A document's own layout switches, on top of the design. <paramref name="ShowSku"/> and <paramref name="PreviousBalance"/> apply to
/// invoices; <paramref name="PageNumbers"/>, <paramref name="Margins"/> and the watermark to A4 / A5 only.
/// </summary>
public sealed record DocumentLayout(
    MarginSize Margins, bool AmountInWords, bool ShowSku, bool PreviousBalance, bool BankDetails, bool StampBox, bool Qr, bool PageNumbers,
    WatermarkSetting Watermark)
{
    public static DocumentLayout Default { get; } =
        new(MarginSize.Normal, true, true, true, false, false, false, false, new WatermarkSetting(WatermarkKind.None, null, 8, 60, -30));

    public static DocumentLayout Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Default;
        try { return JsonSerializer.Deserialize<DocumentLayout>(json, PrintDesigns.Json) is { Watermark: not null } l ? l : Default; }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return Default; }
    }

    public static DocumentLayout Validate(DocumentLayout? l)
    {
        if (l is null) return Default;
        if (!Enum.IsDefined(l.Margins)) throw Invalid("Choose the margins.");
        var w = l.Watermark ?? Default.Watermark;
        if (!Enum.IsDefined(w.Kind)) throw Invalid("Choose a watermark: none, the logo or a text.");
        if (w.Opacity is < 2 or > 40) throw Invalid("Watermark strength is 2 to 40%.");
        if (w.Size is < 10 or > 100) throw Invalid("Watermark size is 10 to 100%.");
        if (w.Angle is < -90 or > 90) throw Invalid("Watermark angle is -90 to 90 degrees.");
        var text = w.Text?.Trim();
        if (text is { Length: > 40 }) throw Invalid("The watermark text is at most 40 characters.");
        if (w.Kind == WatermarkKind.Text && string.IsNullOrEmpty(text)) throw Invalid("Type the watermark text, e.g. PAID.");
        return l with { Watermark = w with { Text = string.IsNullOrEmpty(text) ? null : text } };
    }

    public string Write() => JsonSerializer.Serialize(this, PrintDesigns.Json);

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PrintErrors.Invalid, message);
}
