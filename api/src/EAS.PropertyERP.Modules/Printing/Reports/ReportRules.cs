using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Printing;

namespace EAS.PropertyERP.Modules.Printing.Reports;

/// <summary>Reading, writing and checking reports and the letterhead before they are saved or drawn.</summary>
public static partial class ReportRules
{
    public const int CurrentVersion = 1;
    public const int MaxTemplates = 8;
    public const int MaxElementsPerTemplate = 400;
    public const int MaxText = 2000;
    public const int MaxImageChars = 900_000;   // ~650 KB of image
    public const int MaxImagesChars = 3_000_000;
    public const int MaxPrompts = 10;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Json);

    /// <summary>A stored report; null when it cannot be read (a design of an older kind).</summary>
    public static ReportPack? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var p = JsonSerializer.Deserialize<ReportPack>(json, Json);
            return p is { Templates.Count: > 0 } && ReportSources.Get(p.Source) is not null ? Validate(p) : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ProblemException or ArgumentException or NullReferenceException)
        {
            return null;
        }
    }

    public static LetterheadDesign ReadLetterhead(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return ReportStarters.Letterhead();
        try
        {
            var l = JsonSerializer.Deserialize<LetterheadDesign>(json, Json);
            return l is { Header: not null, Footer: not null } ? ValidateLetterhead(l) : ReportStarters.Letterhead();
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ProblemException or ArgumentException or NullReferenceException)
        {
            return ReportStarters.Letterhead();
        }
    }

    /// <summary>The sheet in mm (width, height) of a paper; a roll's height is only the length it is designed on.</summary>
    public static (decimal W, decimal H) Sheet(PaperSize paper, PageOrientation o)
    {
        var (w, h) = paper switch
        {
            PaperSize.A5 => (148m, 210m),
            PaperSize.B5 => (176m, 250m),
            PaperSize.Thermal80 => (80m, 297m),
            PaperSize.Thermal58 => (58m, 297m),
            _ => (210m, 297m),
        };
        return o == PageOrientation.Landscape && paper is not (PaperSize.Thermal80 or PaperSize.Thermal58) ? (h, w) : (w, h);
    }

    public static decimal ContentWidth(ReportTemplate t) => Sheet(t.Paper, t.Orientation).W - 2 * t.Margin;

    /// <summary>
    /// Checks a report: its data source, 1–8 templates, every band and element. Positions are kept inside the band (clamped,
    /// not refused); a field the data does not have is refused. One template ends up the default: the one marked, if it can
    /// print, else the first active one with something on it.
    /// </summary>
    public static ReportPack Validate(ReportPack p)
    {
        if (p is null) throw Invalid("Send the report.");
        var source = ReportSources.Get(p.Source) ?? throw Invalid("Choose what the report is for (its module).");
        var prompts = ValidatePrompts(p.Prompts);
        if (p.Templates is null || p.Templates.Count == 0) throw Invalid("A report needs at least one template.");
        if (p.Templates.Count > MaxTemplates) throw Invalid($"A report holds at most {MaxTemplates} templates.");
        var ids = new HashSet<string>();
        var images = new int[1];
        var templates = new List<ReportTemplate>();
        foreach (var t in p.Templates)
        {
            if (t is null || !Id(t.Id) || !ids.Add(t.Id)) throw Invalid("Every template needs its own id.");
            templates.Add(Template(t, source, prompts, images));
        }
        if (images[0] > MaxImagesChars) throw Invalid("The pictures in this report are too big together. Use smaller ones.");

        // One default: the marked one if it can print, else the first that can.
        var marked = templates.FindIndex(t => t.IsDefault && t.Active && !t.IsEmpty);
        if (marked < 0) marked = templates.FindIndex(t => t.Active && !t.IsEmpty);
        templates = templates.Select((t, i) => t with { IsDefault = i == marked }).ToList();
        return new ReportPack(CurrentVersion, source.Key, templates, prompts);
    }

    private static List<ReportPrompt> ValidatePrompts(IReadOnlyList<ReportPrompt>? prompts)
    {
        var list = prompts ?? [];
        if (list.Count > MaxPrompts) throw Invalid($"A report asks at most {MaxPrompts} values when printing.");
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return list.Select(x =>
        {
            if (x is null || string.IsNullOrWhiteSpace(x.Key) || !PromptKey().IsMatch(x.Key) || !keys.Add(x.Key))
                throw Invalid("Each value asked when printing needs its own short key (letters and digits).");
            var label = x.Label?.Trim();
            if (string.IsNullOrEmpty(label) || label.Length > 40) throw Invalid("Give each value asked when printing a label of at most 40 characters.");
            return new ReportPrompt(x.Key, label);
        }).ToList();
    }

    private static ReportTemplate Template(ReportTemplate t, ReportSource source, IReadOnlyList<ReportPrompt> prompts, int[] images)
    {
        var name = t.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 40) throw Invalid("Give each template a name of at most 40 characters.");
        if (!Enum.IsDefined(t.Paper)) throw Invalid("Choose a paper: A4, A5, 80 mm or 58 mm.");
        if (!Enum.IsDefined(t.Theme)) throw Invalid("Choose a theme.");
        var thermal = t.Paper is PaperSize.Thermal80 or PaperSize.Thermal58;
        var orientation = thermal || !Enum.IsDefined(t.Orientation) ? PageOrientation.Portrait : t.Orientation;
        var margin = Math.Round(Clamp(t.Margin, thermal ? 0 : 3, thermal ? 8 : 25), 1);
        var width = Sheet(t.Paper, orientation).W - 2 * margin;
        if (t.Sections is null || t.Sections.Count > 3) throw Invalid("A template has at most 3 lists.");
        if (t.Top is null || t.Bottom is null || t.Footer is null) throw Invalid("Send every band of the template.");

        var ctx = new Ctx(source, prompts, width, new HashSet<string>());
        var top = Band(t.Top, ctx, null, false, images);
        var sectionIds = new HashSet<string>();
        var sections = t.Sections.Select(s =>
        {
            if (s is null || !Id(s.Id) || !sectionIds.Add(s.Id)) throw Invalid("Every list of a template needs its own id.");
            var list = source.List(s.List) ?? throw Invalid($"{source.Label} has no list \"{s.List}\".");
            if (s.Headings is null || s.Row is null) throw Invalid("Send the headings and row bands of each list.");
            var groups = s.Groups ?? [];
            if (groups.Count > 2) throw Invalid("A list breaks into at most 2 levels of groups.");
            var groupIds = new HashSet<string>();
            var cleanGroups = groups.Select(g =>
            {
                if (g is null || !Id(g.Id) || !groupIds.Add(g.Id)) throw Invalid("Every group needs its own id.");
                var field = source.Find(g.Field ?? "");
                if (field is null || !g.Field!.StartsWith(list.Key + ".", StringComparison.OrdinalIgnoreCase))
                    throw Invalid($"Group the list on one of its own fields ({list.Label}).");
                var part = field.Type == FieldType.Date && Enum.IsDefined(g.DatePart) ? g.DatePart : DatePart.None;
                if (g.Head is null || g.Foot is null) throw Invalid("Send the group's head and total bands.");
                return new ReportGroup(g.Id, field.Key, part, Band(g.Head, ctx, list.Key, false, images), Band(g.Foot, ctx, list.Key, false, images));
            }).ToList();
            return new ReportSection(s.Id, list.Key, Band(s.Headings, ctx, list.Key, false, images), Band(s.Row, ctx, list.Key, true, images),
                cleanGroups, s.RepeatHeadings);
        }).ToList();
        var bottom = Band(t.Bottom, ctx, null, false, images);
        var footer = Band(t.Footer, ctx, null, false, images);
        return new ReportTemplate(t.Id, name, t.Active, t.IsDefault, t.Paper, orientation, margin, t.Theme, Color(t.Accent, "#0F4C4C")!,
            t.Letterhead && !thermal, top, sections, bottom, footer);
    }

    public static LetterheadDesign ValidateLetterhead(LetterheadDesign l)
    {
        if (l is null || l.Header is null || l.Footer is null) throw Invalid("Send the letterhead.");
        var images = new int[1];
        var source = ReportSources.All[0];
        var ctx = new Ctx(source with { Fields = [], Lists = [] }, [], LetterheadDesign.DesignWidth, new HashSet<string>());
        var header = Band(l.Header, ctx, null, false, images);
        var footer = Band(l.Footer, ctx, null, false, images);
        if (images[0] > MaxImagesChars) throw Invalid("The pictures in the letterhead are too big together. Use smaller ones.");
        var w = l.Watermark ?? new Watermark(WatermarkKind.None);
        if (!Enum.IsDefined(w.Kind)) throw Invalid("Choose a watermark: none, a text or the logo.");
        var text = w.Text?.Trim();
        if (text is { Length: > 40 }) throw Invalid("The watermark text is at most 40 characters.");
        if (w.Kind == WatermarkKind.Text && string.IsNullOrEmpty(text)) throw Invalid("Type the watermark text, e.g. PAID or the company name.");
        var mark = new Watermark(w.Kind, string.IsNullOrEmpty(text) ? null : text, (int)Clamp(w.Opacity, 2, 40), (int)Clamp(w.Size, 10, 100), (int)Clamp(w.Angle, -90, 90));
        return new LetterheadDesign(CurrentVersion, header, footer, mark);
    }

    private sealed record Ctx(ReportSource Source, IReadOnlyList<ReportPrompt> Prompts, decimal Width, HashSet<string> Ids);

    private static ReportBand Band(ReportBand b, Ctx ctx, string? list, bool row, int[] images)
    {
        var elements = b.Elements ?? [];
        if (ctx.Ids.Count + elements.Count > MaxElementsPerTemplate) throw Invalid($"A template holds at most {MaxElementsPerTemplate} elements.");
        var clean = new List<ReportElement>(elements.Count);
        foreach (var e in elements) clean.Add(Element(e, ctx, list, row, images));
        var bottom = clean.Count == 0 ? 0 : clean.Max(e => e.Y + e.H);
        var height = Math.Round(Math.Max(Clamp(b.Height, 0, 400), bottom), 2);
        return new ReportBand(height, clean, b.Shrink, Color(b.Fill, null));
    }

    private static ReportElement Element(ReportElement e, Ctx ctx, string? list, bool row, int[] images)
    {
        if (e is null || !Id(e.Id)) throw Invalid("Every element needs an id of letters, digits, - or _.");
        if (!ctx.Ids.Add(e.Id)) throw Invalid($"Two elements share the id \"{e.Id}\".");
        if (!Enum.IsDefined(e.Type)) throw Invalid("An element has an unknown type.");
        if (e.Text is { Length: > MaxText }) throw Invalid($"An element's text is at most {MaxText} characters.");
        if (e.Prefix is { Length: > 30 } || e.Suffix is { Length: > 30 }) throw Invalid("A field's text before or after is at most 30 characters.");
        var line = e.Type == ElementKind.Line;
        var w = Clamp(e.W, line && e.Vertical ? 0 : 1, ctx.Width);
        var h = Clamp(e.H, line ? 0 : 1, 400);
        var x = Clamp(e.X, 0, ctx.Width - w);
        var y = Clamp(e.Y, 0, 400 - h);

        string? field = null;
        var aggregate = Aggregate.None;
        if (e.Type == ElementKind.Field)
        {
            var f = Resolve(e.Field, ctx) ?? throw Invalid(string.IsNullOrWhiteSpace(e.Field)
                ? "Choose the field this element shows."
                : $"\"{e.Field}\" is not a field of {ctx.Source.Label}.");
            field = f.Key;
            var listField = IsListField(field, ctx.Source);
            aggregate = Enum.IsDefined(e.Aggregate) ? e.Aggregate : Aggregate.None;
            if (!listField || f.Type is not (FieldType.Money or FieldType.Qty or FieldType.Number)) aggregate = aggregate == Aggregate.Count && listField ? aggregate : Aggregate.None;
            if (row && aggregate != Aggregate.Running) aggregate = Aggregate.None;
            if (!row && aggregate == Aggregate.Running) aggregate = Aggregate.Sum;
        }
        if (e.Type is ElementKind.Text or ElementKind.Qr or ElementKind.Barcode)
            foreach (var key in ReportFormat.Placeholders(e.Text))
                if (Resolve(key, ctx) is null) throw Invalid($"\"{key}\" is not a field of {ctx.Source.Label}.");
        string? showIf = null;
        if (!string.IsNullOrWhiteSpace(e.ShowIf)) showIf = (Resolve(e.ShowIf, ctx) ?? throw Invalid($"\"{e.ShowIf}\" is not a field of {ctx.Source.Label}.")).Key;

        string? image = null;
        if (e.Type == ElementKind.Image)
        {
            image = string.IsNullOrEmpty(e.Image) ? "logo" : e.Image;
            if (image != "logo")
            {
                if (image.Length > MaxImageChars) throw Invalid("An image is at most about 650 KB. Use a smaller picture.");
                if (!ImagePattern().IsMatch(image)) throw Invalid("An image must be a PNG, JPEG, WebP or GIF picture.");
                images[0] += image.Length;
            }
        }
        var dateFormat = e.DateFormat is { Length: > 0 } df && ReportFormat.DateFormats.Contains(df) ? df : null;
        return e with
        {
            X = R(x), Y = R(y), W = R(w), H = R(h), Field = field, Aggregate = aggregate,
            Format = Enum.IsDefined(e.Format) ? e.Format : FieldFormat.Auto, DateFormat = dateFormat,
            Decimals = e.Decimals is { } d ? Math.Clamp(d, 0, 4) : null, Prefix = Empty(e.Prefix), Suffix = Empty(e.Suffix), ShowIf = showIf,
            Font = Enum.IsDefined(e.Font) ? e.Font : ReportFont.Theme, Size = e.Size is { } s ? Clamp(s, 4, 72) : null, Color = Color(e.Color, null),
            Align = Enum.IsDefined(e.Align) ? e.Align : TextAlign.Left, VAlign = Enum.IsDefined(e.VAlign) ? e.VAlign : VerticalAlign.Top,
            Dir = Enum.IsDefined(e.Dir) ? e.Dir : TextDirection.Auto, Fill = Color(e.Fill, null), Border = Clamp(e.Border, 0, 6),
            BorderColor = Color(e.BorderColor, null), BorderStyle = Enum.IsDefined(e.BorderStyle) ? e.BorderStyle : StrokeStyle.Solid,
            Radius = Clamp(e.Radius, 0, 20), Padding = Clamp(e.Padding, 0, 10), Image = image,
            Fit = Enum.IsDefined(e.Fit) ? e.Fit : ImageFit.Contain, Barcode = Enum.IsDefined(e.Barcode) ? e.Barcode : BarcodeFormat.Code128,
            Text = e.Type is ElementKind.Field or ElementKind.Line or ElementKind.Box or ElementKind.Image ? null : e.Text,
        };
    }

    /// <summary>
    /// A field of the company, the document, a list (outside its own bands it is that list's total, or its first row) or a
    /// value asked when printing.
    /// </summary>
    private static ReportField? Resolve(string? key, Ctx ctx) =>
        string.IsNullOrWhiteSpace(key) ? null : ReportSources.Find(ctx.Source, key.Trim(), ctx.Prompts);

    public static bool IsListField(string key, ReportSource source) =>
        source.Lists.Any(l => key.StartsWith(l.Key + ".", StringComparison.OrdinalIgnoreCase));

    private static string? Empty(string? s) => string.IsNullOrEmpty(s) ? null : s;

    /// <summary>A colour as #RRGGBB (upper case), empty = <paramref name="fallback"/>; anything else is refused.</summary>
    private static string? Color(string? value, string? fallback)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return fallback;
        if (v.Equals("transparent", StringComparison.OrdinalIgnoreCase)) return fallback;
        if (!HexColor().IsMatch(v)) throw Invalid("A colour is a hex code like #0F4C4C.");
        return v.ToUpperInvariant();
    }

    private static bool Id(string? id) => id is { Length: > 0 and <= 24 } && IdPattern().IsMatch(id);
    public static decimal Clamp(decimal v, decimal min, decimal max) => Math.Min(Math.Max(v, min), max);
    private static decimal R(decimal v) => Math.Round(v, 2);
    public static ProblemException Invalid(string message) => ProblemException.BadRequest(PrintErrors.Invalid, message);

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[a-z][A-Za-z0-9]{0,23}$")]
    private static partial Regex PromptKey();

    [GeneratedRegex(@"^data:image/(png|jpeg|webp|gif);base64,[A-Za-z0-9+/=]+$")]
    private static partial Regex ImagePattern();
}
