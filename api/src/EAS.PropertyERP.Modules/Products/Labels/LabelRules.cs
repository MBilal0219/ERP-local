using System.Text.Json;
using System.Text.Json.Serialization;
using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Labels;

public static class LabelErrors
{
    public const string TemplateNotFound = "label_template_not_found";
    public const string TemplateInvalid = "label_template_invalid";
    public const string TemplateNameTaken = "label_template_name_taken";
    public const string TemplateIsDefault = "label_template_is_default";
    public const string StarterNotFound = "label_starter_not_found";
    public const string TemplatePrinted = "label_template_printed";
    public const string PrinterNotFound = "label_printer_not_found";
    public const string PrinterInvalid = "label_printer_invalid";
    public const string PrinterNameTaken = "label_printer_name_taken";
    public const string PrintInvalid = "label_print_invalid";
}

/// <summary>The checks a label design must pass (module 06b §4–5), the same in the designer and on the server.</summary>
public static class LabelRules
{
    public const decimal MinSizeMm = 10;
    public const decimal MaxSizeMm = 300;
    public const int MaxElements = 60;
    /// <summary>A QR or Data Matrix smaller than this does not scan reliably from a thermal print.</summary>
    public const decimal MinSquareCodeMm = 8;
    /// <summary>Bars shorter than this do not scan reliably.</summary>
    public const decimal MinBarHeightMm = 4;

    /// <summary>How designs are stored in LabelTemplates.Design: camelCase, enums as names (as the API sends them).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static bool IsSquare(BarcodeSymbology s) => s is BarcodeSymbology.QrCode or BarcodeSymbology.DataMatrix;

    /// <summary>Null when the template is fine, else the first problem in words.</summary>
    public static string? Problem(SaveLabelTemplateCommand t)
    {
        if (string.IsNullOrWhiteSpace(t.Name) || t.Name.Trim().Length > 80) return "Give the template a name (at most 80 letters).";
        if (!Enum.IsDefined(t.TargetType)) return "Choose what the label prints.";
        if (t.WidthMm is < MinSizeMm or > MaxSizeMm || t.HeightMm is < MinSizeMm or > MaxSizeMm)
            return $"A label is {MinSizeMm} to {MaxSizeMm} mm wide and high.";
        if (t.Design?.Sheet is not { } sheet || t.Design.Elements is null) return "The design is missing.";
        if (SheetProblem(sheet, t.WidthMm, t.HeightMm) is { } sheetProblem) return sheetProblem;
        if (t.Design.Elements.Count > MaxElements) return $"A label holds at most {MaxElements} elements.";
        if (t.Design.Elements.Select(e => e.Id).Distinct().Count() != t.Design.Elements.Count) return "Two elements have the same id.";
        foreach (var e in t.Design.Elements)
            if (ElementProblem(e, t.WidthMm, t.HeightMm) is { } problem) return problem;
        return null;
    }

    private static string? SheetProblem(LabelSheet s, decimal w, decimal h)
    {
        if (!Enum.IsDefined(s.Layout)) return "Choose roll or sheet.";
        if (s.Layout == LabelLayout.Roll) return null;
        if (s.Columns is < 1 or > 20 || s.Rows is < 1 or > 40) return "A sheet has 1 to 20 columns and 1 to 40 rows.";
        if (s.PageWidthMm is < 50 or > 500 || s.PageHeightMm is < 50 or > 500) return "The page is 50 to 500 mm wide and high.";
        if (s.GapXMm < 0 || s.GapYMm < 0 || s.MarginTopMm < 0 || s.MarginLeftMm < 0) return "Gaps and margins cannot be negative.";
        var across = s.MarginLeftMm + s.Columns * w + (s.Columns - 1) * s.GapXMm;
        var down = s.MarginTopMm + s.Rows * h + (s.Rows - 1) * s.GapYMm;
        if (across > s.PageWidthMm + 0.01m) return $"{s.Columns} labels across need {across:0.#} mm; the page is {s.PageWidthMm:0.#} mm wide.";
        if (down > s.PageHeightMm + 0.01m) return $"{s.Rows} rows need {down:0.#} mm; the page is {s.PageHeightMm:0.#} mm high.";
        return null;
    }

    private static string? ElementProblem(LabelElement e, decimal w, decimal h)
    {
        var name = Describe(e);
        if (string.IsNullOrWhiteSpace(e.Id) || e.Id.Length > 40) return "An element has no id.";
        if (!Enum.IsDefined(e.Kind)) return "An element has an unknown kind.";
        if (e.X < 0 || e.Y < 0 || e.X + e.W > w + 0.01m || e.Y + e.H > h + 0.01m) return $"{name} sticks out of the label.";
        var minSide = e.Kind == LabelElementKind.Line ? 0 : 0.5m;
        if (e.W < minSide || e.H < minSide || (e.Kind == LabelElementKind.Line && e.W + e.H < 0.5m)) return $"{name} is too small.";
        switch (e.Kind)
        {
            case LabelElementKind.Code:
                if (e.Symbology is not { } s || !Enum.IsDefined(s)) return "Choose the type of each code.";
                if (IsSquare(s))
                {
                    if (Math.Min(e.W, e.H) < MinSquareCodeMm) return $"{name} needs at least {MinSquareCodeMm} × {MinSquareCodeMm} mm to scan.";
                    if (e.Content is { } c && !Enum.IsDefined(c)) return $"{name} has an unknown content.";
                    if (e.Content is QrContent.Link or QrContent.Fields && string.IsNullOrWhiteSpace(e.Template))
                        return e.Content == QrContent.Link ? $"{name}: type the link." : $"{name}: type the text it holds.";
                }
                else
                {
                    if (e.Content is not (null or QrContent.Code)) return $"{name}: only QR and Data Matrix codes hold links or text.";
                    if (e.H < MinBarHeightMm) return $"{name}: bars need at least {MinBarHeightMm} mm of height.";
                }
                if (e.Logo && s != BarcodeSymbology.QrCode) return "Only a QR code can carry the logo; put it beside the barcode instead.";
                if (e.Template is { Length: > 300 }) return $"{name}: the content is at most 300 characters.";
                break;
            case LabelElementKind.Field:
                if (!LabelFields.IsKnown(e.Field)) return "Choose what each field shows.";
                if (TextProblem(e, name) is { } fieldText) return fieldText;
                break;
            case LabelElementKind.Text:
                if (string.IsNullOrWhiteSpace(e.Text) || e.Text.Length > 200) return "Each text says something (at most 200 letters).";
                if (TextProblem(e, name) is { } text) return text;
                break;
            case LabelElementKind.Line or LabelElementKind.Box:
                if (e.StrokeMm is < 0.1m or > 3) return $"{name}: the line is 0.1 to 3 mm thick.";
                break;
        }
        return null;
    }

    private static string? TextProblem(LabelElement e, string name)
    {
        if (e.FontPt is < 4 or > 72) return $"{name}: the text is 4 to 72 pt.";
        if (e.MaxLines is < 1 or > 6) return $"{name}: 1 to 6 lines.";
        if (!Enum.IsDefined(e.Align)) return $"{name}: choose the alignment.";
        return null;
    }

    private static string Describe(LabelElement e) => e.Kind switch
    {
        LabelElementKind.Code => e.Symbology is { } s && IsSquare(s) ? "A QR code" : "A barcode",
        LabelElementKind.Field => "A field",
        LabelElementKind.Text => "A text",
        LabelElementKind.Logo => "The logo",
        LabelElementKind.Line => "A line",
        _ => "A box",
    };
}
