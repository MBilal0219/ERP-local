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
