using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Printing;

/// <summary>The documents the print engine draws (module 01d). New documents are added here and get their own settings row.</summary>
public enum PrintDocumentKind
{
    Voucher = 1,
    SaleInvoice = 2,
}

/// <summary>A4 / A5 sheets, or a thermal receipt roll (80 or 58 mm wide, as long as the document).</summary>
public enum PaperSize
{
    A4 = 1,
    A5 = 2,
    Thermal80 = 3,
    Thermal58 = 4,
}

/// <summary>How one kind of document prints for a company (module 01d). One row per kind; missing = the defaults.</summary>
public class PrintDocumentSetting : ITenantOwned
{
    public const int MaxTerms = 1000;
    public const int MaxFooter = 200;
    public const int MaxSignatures = 4;

    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public PrintDocumentKind Kind { get; set; }
    public PaperSize Paper { get; set; } = PaperSize.A4;
    /// <summary>Null = the document's own title ("Sales invoice").</summary>
    public string? Title { get; set; }
    public bool ShowLogo { get; set; } = true;
    /// <summary>Urdu names of items and customers next to the English ones (Noto Nastaliq Urdu).</summary>
    public bool ShowUrdu { get; set; } = true;
    /// <summary>Terms and conditions under the lines; new lines kept.</summary>
    public string? Terms { get; set; }
    /// <summary>A short line at the bottom ("Thank you for your business").</summary>
    public string? Footer { get; set; }
    /// <summary>Signature boxes, separated by "|" ("Prepared by|Checked by|Approved by"); empty = none.</summary>
    public string? Signatures { get; set; }
    /// <summary>1–3 copies, each page marked ("Customer copy", "Office copy", "Store copy").</summary>
    public int Copies { get; set; } = 1;
    /// <summary>Margins, body and footer switches and the watermark, as JSON; null = the defaults.</summary>
    public string? Layout { get; set; }
    /// <summary>The template the document prints with; null = the built-in Classic design.</summary>
    public Guid? TemplateId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedByUserId { get; set; }
}

/// <summary>
/// A print template (module 01d print designer): how a page looks (colour, fonts, letterhead placed by hand, body blocks,
/// receipt sizes), as JSON. Started from a ready design or a blank page; documents choose which one they print with.
/// </summary>
public class PrintTemplate : ITenantOwned
{
    public const int MaxName = 60;
    public const int MaxPerCompany = 30;

    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Design { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedByUserId { get; set; }
}
