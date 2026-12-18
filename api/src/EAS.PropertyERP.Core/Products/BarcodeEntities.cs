using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>What a code points at (module 06b §2). Documents get no rows: their QR is built from the document number.</summary>
public enum BarcodeTargetType
{
    /// <summary>A product's variant (a product without colours or sizes: its default variant); with a pack unit for a pack code.</summary>
    Variant = 1,
    Batch = 2,
    Store = 3,
    Party = 4,
    Employee = 5,
    Asset = 6,
    Custom = 7,
}

/// <summary>The symbologies the ERP makes codes in; the label renderer draws any other type too.</summary>
public enum BarcodeSymbology
{
    Code128 = 1,
    Ean13 = 2,
    Ean8 = 3,
    UpcA = 4,
    Itf14 = 5,
    Gs1_128 = 6,
    QrCode = 7,
    DataMatrix = 8,
    Code39 = 9,
}

public enum BarcodeSource
{
    /// <summary>Made by the company's number rule.</summary>
    Generated = 1,
    /// <summary>Printed on the supplier's goods.</summary>
    Supplier = 2,
    /// <summary>Typed by hand.</summary>
    Manual = 3,
}

/// <summary>
/// One code of the company (ERP module 06b §2): a key, never the data. One thing can have several codes (own, supplier's,
/// one per pack); one code means one thing. A printed code is switched off, not deleted, so an old label still says what it was.
/// </summary>
public class Barcode : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public BarcodeTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
    /// <summary>Variant codes: the product (kept for listing a product's codes).</summary>
    public Guid? ProductId { get; set; }
    /// <summary>A pack code: the product unit (Dozen, Carton); null = one base unit.</summary>
    public Guid? ProductUnitId { get; set; }
    /// <summary>Base units one scan stands for (a carton of 12 = 12).</summary>
    public decimal Qty { get; set; } = 1;
    public string Code { get; set; } = default!;
    public BarcodeSymbology Symbology { get; set; } = BarcodeSymbology.Code128;
    public BarcodeSource Source { get; set; } = BarcodeSource.Generated;
    /// <summary>The code labels print by default; one per target and unit.</summary>
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>The company's barcode rules (module 06b §3–4): how item codes are made, and the logo in QR codes.</summary>
public class BarcodeSettings : ITenantOwned
{
    public const string DefaultPattern = "{SKU}";

    public Guid TenantId { get; set; }
    /// <summary>Code 128 (pattern) or EAN-13 (GS1 prefix or the in-store 2… range) for item codes.</summary>
    public BarcodeSymbology ItemSymbology { get; set; } = BarcodeSymbology.Code128;
    /// <summary>Tokens: {PREFIX} {SKU} {CATEGORY} {FAMILY} {UNIT} {YEAR} {SEQ:n} {CHECK}.</summary>
    public string ItemPattern { get; set; } = DefaultPattern;
    public string? Prefix { get; set; }
    /// <summary>GS1 company prefix (digits); null = the in-store range, valid for the company's own scanning only.</summary>
    public string? Gs1Prefix { get; set; }
    /// <summary>The next {SEQ} / EAN item number.</summary>
    public long NextSeq { get; set; } = 1;
    /// <summary>Make a code for every new item and variant when it is saved.</summary>
    public bool AutoOnCreate { get; set; }
    /// <summary>QR codes show the company logo in their centre (error correction H).</summary>
    public bool QrLogo { get; set; } = true;
    /// <summary>Logo size as a percent of the QR's area; at most 20.</summary>
    public int QrLogoPercent { get; set; } = 16;
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>
/// One label's design (module 06b step 2): its size, roll or A4 sheet, and the elements on it. The elements live in
/// <see cref="Design"/> as JSON (the module's LabelDesign); width and height are columns too, for lists and checks.
/// </summary>
public class LabelTemplate : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    /// <summary>What it prints: an item (variant), batch, store rack, party, employee, asset, or free text.</summary>
    public BarcodeTargetType TargetType { get; set; } = BarcodeTargetType.Variant;
    public decimal WidthMm { get; set; }
    public decimal HeightMm { get; set; }
    public string Design { get; set; } = "{}";
    /// <summary>The built-in starter it was copied from, if any.</summary>
    public string? StarterKey { get; set; }
    /// <summary>The one a print of its target type starts with.</summary>
    public bool IsDefault { get; set; }
    /// <summary>The printer a print with this template starts with (step 3); null = the branch's default.</summary>
    public Guid? PrinterProfileId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>A4 sticker sheet, label roll (thermal), or a receipt roll 58 / 80 mm wide.</summary>
public enum PrinterKind { Sheet = 1, LabelRoll = 2, Receipt58 = 3, Receipt80 = 4 }

/// <summary>
/// One printer (module 06b step 3): what paper it takes, its resolution (bars are rounded to whole printer dots, which
/// keeps cheap thermal printers readable) and an offset for a printer that prints a little off. Per branch, or for all.
/// Printing goes through the browser (exact @page sizes in mm, codes as SVG).
/// </summary>
public class PrinterProfile : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    /// <summary>Null = every branch.</summary>
    public Guid? BranchId { get; set; }
    public PrinterKind Kind { get; set; } = PrinterKind.LabelRoll;
    /// <summary>203, 300 or 600 dots per inch (an A4 printer is treated as 600).</summary>
    public int Dpi { get; set; } = 203;
    public decimal OffsetXMm { get; set; }
    public decimal OffsetYMm { get; set; }
    /// <summary>The one a print starts with in its branch (one per branch, and one for all branches).</summary>
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Remarks { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>
/// One print of labels (the print log): which template, which printer, from where, how many labels of how many items.
/// A template that has been printed with is kept (switched off instead of deleted), so the log keeps its name.
/// </summary>
public class LabelPrintLog : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid TemplateId { get; set; }
    public Guid? PrinterProfileId { get; set; }
    /// <summary>screen, product, purchase, stock, batch or quick.</summary>
    public string Source { get; set; } = default!;
    /// <summary>The purchase, stock document, batch or product printed from.</summary>
    public Guid? SourceId { get; set; }
    public int Labels { get; set; }
    public int Items { get; set; }
    /// <summary>"Brass tap 1/2 × 12, Mixer × 6, …" (cut to fit).</summary>
    public string? Summary { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}
