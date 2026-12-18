using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Labels;

/// <summary>Roll: one label after another on a roll printer. Sheet: a grid of labels on an A4 sticker sheet.</summary>
public enum LabelLayout { Roll = 1, Sheet = 2 }

public enum LabelElementKind { Code = 1, Field = 2, Text = 3, Logo = 4, Line = 5, Box = 6 }

/// <summary>What a QR (or Data Matrix) code holds: the item's code, a link, text built from fields, or a contact card.</summary>
public enum QrContent { Code = 1, Link = 2, Fields = 3, VCard = 4 }

public enum LabelAlign { Start = 1, Center = 2, End = 3 }

/// <summary>How labels sit on the paper. Page size, grid, gaps and margins matter only for <see cref="LabelLayout.Sheet"/>.</summary>
public sealed record LabelSheet(
    LabelLayout Layout = LabelLayout.Roll, decimal PageWidthMm = 210, decimal PageHeightMm = 297, int Columns = 1, int Rows = 1,
    decimal GapXMm = 0, decimal GapYMm = 0, decimal MarginTopMm = 0, decimal MarginLeftMm = 0);

/// <summary>
/// One thing on a label, placed in mm from the label's top-left corner.
/// Code: <see cref="Symbology"/>, and for QR / Data Matrix the <see cref="Content"/> (with <see cref="Template"/> for a
/// link or fields text) and <see cref="Logo"/> (QR only); <see cref="ShowText"/> prints the digits under a barcode.
/// Field: <see cref="Field"/> (see <see cref="LabelFields"/>). Text: <see cref="Text"/>. Line / Box: <see cref="StrokeMm"/>.
/// </summary>
public sealed record LabelElement(
    string Id, LabelElementKind Kind, decimal X, decimal Y, decimal W, decimal H,
    BarcodeSymbology? Symbology = null, QrContent? Content = null, string? Template = null, bool Logo = false, bool ShowText = true,
    string? Field = null, string? Text = null, decimal FontPt = 8, bool Bold = false, LabelAlign Align = LabelAlign.Start, int MaxLines = 1,
    bool Shrink = true, decimal StrokeMm = 0.3m);

/// <summary>A label's design. Thermal: the printer prints black only, so the logo is turned black and white.</summary>
public sealed record LabelDesign(LabelSheet Sheet, IReadOnlyList<LabelElement> Elements, bool Thermal = true);

public sealed record LabelTemplateItem(
    Guid Id, string Name, BarcodeTargetType TargetType, decimal WidthMm, decimal HeightMm, LabelDesign Design, string? StarterKey,
    bool IsDefault, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, Guid? PrinterProfileId = null, bool Printed = false);

public sealed record SaveLabelTemplateCommand(
    string Name, BarcodeTargetType TargetType, decimal WidthMm, decimal HeightMm, LabelDesign Design, bool IsDefault, bool IsActive,
    string? StarterKey = null, Guid? PrinterProfileId = null);

/// <summary>A built-in design a company copies and then edits.</summary>
public sealed record LabelStarter(
    string Key, string Name, string Description, BarcodeTargetType TargetType, decimal WidthMm, decimal HeightMm, LabelDesign Design);

/// <summary>
/// What one label prints: field values by key (<see cref="LabelFields"/>, plus "attr:Colour" style keys for a variant's
/// values and the product's attributes), and the code with its type.
/// </summary>
public sealed record LabelData(string Title, IReadOnlyDictionary<string, string?> Fields, string? Code, BarcodeSymbology Symbology);

/// <summary>The field keys a Field element can show.</summary>
public static class LabelFields
{
    public const string Name = "name";
    public const string NameUr = "nameUr";
    public const string Sku = "sku";
    public const string Code = "code";
    public const string Unit = "unit";
    public const string Pack = "pack";
    public const string Qty = "qty";
    public const string Price = "price";
    public const string Wholesale = "wholesale";
    public const string Dealer = "dealer";
    public const string Batch = "batch";
    public const string Date = "date";
    public const string Store = "store";
    public const string Company = "company";
    public const string BranchPhone = "branchPhone";
    public const string Variant = "variant";
    public const string AttributePrefix = "attr:";

    public static readonly IReadOnlyList<string> All =
        [Name, NameUr, Sku, Code, Unit, Pack, Qty, Price, Wholesale, Dealer, Batch, Date, Store, Company, BranchPhone, Variant];

    public static bool IsKnown(string? key) =>
        key is not null && (All.Contains(key) || (key.StartsWith(AttributePrefix, StringComparison.Ordinal) && key.Length is > 5 and <= 65));
}

// ---- Step 3: printers and printing ----

public sealed record PrinterProfileItem(
    Guid Id, string Name, Guid? BranchId, string? BranchName, PrinterKind Kind, int Dpi, decimal OffsetXMm, decimal OffsetYMm,
    bool IsDefault, bool IsActive, string? Remarks);

public sealed record SavePrinterProfileCommand(
    string Name, Guid? BranchId, PrinterKind Kind, int Dpi, decimal OffsetXMm, decimal OffsetYMm, bool IsDefault, bool IsActive, string? Remarks);

/// <summary>Where a print starts from: the Print labels screen, or a print button on a product, purchase, stock document or batch.</summary>
public static class PrintSources
{
    public const string Screen = "screen";
    public const string Product = "product";
    public const string Purchase = "purchase";
    public const string Stock = "stock";
    public const string Batch = "batch";
    public const string Quick = "quick";
    public static readonly IReadOnlyList<string> All = [Screen, Product, Purchase, Stock, Batch, Quick];
}

/// <summary>One line of a print: an item (variant and pack, optionally a batch) and how many labels.</summary>
public sealed record PrintRow(Guid VariantId, Guid? ProductUnitId, Guid? BatchId, int Copies, string? Title = null);

/// <summary>The lines a print button starts with (a purchase: one label per received pack), and where they came from.</summary>
public sealed record PrintRows(string Source, Guid? SourceId, string? SourceLabel, IReadOnlyList<PrintRow> Rows);

/// <summary>The label data of each requested line, in the same order.</summary>
public sealed record LabelDataRequest(IReadOnlyList<PrintRow> Rows);

public sealed record LogPrintCommand(Guid TemplateId, Guid? PrinterProfileId, string Source, Guid? SourceId, int Labels, int Items, string? Summary);

public sealed record PrintLogItem(
    Guid Id, Guid TemplateId, string TemplateName, Guid? PrinterProfileId, string? PrinterName, string Source, Guid? SourceId,
    int Labels, int Items, string? Summary, DateTimeOffset CreatedAt, string? PrintedBy);
