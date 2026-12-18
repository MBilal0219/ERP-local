using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Company;

/// <summary>The company's own details for prints and labels (module 06b step 1: the logo used in QR codes and on labels).</summary>
public class CompanyProfile : ITenantOwned
{
    public const int MaxLogoBytes = 512 * 1024;

    public Guid TenantId { get; set; }
    public byte[]? Logo { get; set; }
    /// <summary>image/png, image/jpeg, image/webp or image/svg+xml.</summary>
    public string? LogoContentType { get; set; }
    public DateTimeOffset? LogoUpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}
