using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Barcodes;

public sealed record CompanyLogo(byte[] Data, string ContentType, DateTimeOffset UpdatedAt);

/// <summary>
/// The company logo for QR codes, labels and prints (module 06b step 1). PNG, JPEG or WebP up to 512 KB; SVG is refused, since
/// a logo is served from the ERP's own address and an SVG can carry script.
/// </summary>
public sealed class CompanyLogoService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<CompanyLogo?> GetAsync(CancellationToken ct = default)
    {
        var p = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync(ct);
        return p?.Logo is { Length: > 0 } data ? new CompanyLogo(data, p.LogoContentType!, p.LogoUpdatedAt ?? DateTimeOffset.MinValue) : null;
    }

    public Task SaveAsync(byte[]? data, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        string? type = null;
        if (data is not null)
        {
            if (data.Length is 0 or > CompanyProfile.MaxLogoBytes) throw Invalid("The logo is a picture of at most 512 KB.");
            type = Sniff(data) ?? throw Invalid("Use a PNG, JPEG or WebP picture for the logo.");
        }
        var p = await db.CompanyProfiles.FirstOrDefaultAsync(ct);
        if (p is null)
        {
            p = new CompanyProfile { TenantId = TenantId };
            db.CompanyProfiles.Add(p);
        }
        (p.Logo, p.LogoContentType, p.LogoUpdatedAt, p.UpdatedByUserId) = (data, type, clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.CompanyLogoChanged, TenantId, tenant.UserId ?? Guid.Empty, "CompanyProfile", TenantId,
            new { Removed = data is null, Bytes = data?.Length, Type = type }), ct);
    }, ct);

    /// <summary>The picture type from its first bytes (never from the file name or the browser's word).</summary>
    public static string? Sniff(byte[] d)
    {
        if (d.Length > 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47) return "image/png";
        if (d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
        if (d.Length > 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P') return "image/webp";
        return null;
    }

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(BarcodeErrors.LogoInvalid, message);
}
