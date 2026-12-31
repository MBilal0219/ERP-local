using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Company;

/// <summary>
/// The company's own details for prints and labels: the logo (module 06b step 1, also used in QR codes) and the
/// letterhead every printed document starts with (module 01d). A branch's address and phone are printed when it has them.
/// </summary>
public class CompanyProfile : ITenantOwned
{
    public const int MaxLogoBytes = 512 * 1024;

    public Guid TenantId { get; set; }
    public byte[]? Logo { get; set; }
    /// <summary>image/png, image/jpeg, image/webp or image/svg+xml.</summary>
    public string? LogoContentType { get; set; }
    public DateTimeOffset? LogoUpdatedAt { get; set; }

    // ---- Letterhead (module 01d). Null = not printed; the name falls back to the company's name. ----
    public string? PrintName { get; set; }
    public string? NameUr { get; set; }
    public string? Tagline { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? Ntn { get; set; }
    public string? Strn { get; set; }
    /// <summary>Bank name, account title, account no, IBAN: printed in a box on documents that turn it on.</summary>
    public string? BankDetails { get; set; }
    /// <summary>The letterhead as designed in the report designer (header, footer, watermark), as JSON; null = the ready one.</summary>
    public string? LetterheadDesign { get; set; }
    /// <summary>The sheet every list export prints on (A4 / A5 / B5, portrait, so the table stays inside the letterhead).</summary>
    public Printing.PaperSize ListPaper { get; set; } = Printing.PaperSize.A4;
    public DateTimeOffset? LetterheadUpdatedAt { get; set; }

    // ---- General settings: how the app shows dates and times. Null = the defaults (dd-MMM-yyyy, Asia/Karachi). ----
    public string? DateFormat { get; set; }
    /// <summary>IANA id, e.g. Asia/Karachi. Shows times; the business day (what "today" is for a document) stays Pakistan time.</summary>
    public string? TimeZone { get; set; }
    /// <summary>2:05 PM instead of 14:05.</summary>
    public bool Use12Hour { get; set; } = true;
    public Guid? UpdatedByUserId { get; set; }
}
