using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Company;

/// <summary>The organization's general settings (Settings → General): how dates and times are shown.</summary>
public sealed record GeneralSettings(string DateFormat, string TimeZone, bool Use12Hour);

public sealed class GeneralSettingsService(AppDbContext db, ITenantContext tenant, IAuditLogger audit)
{
    public const string DefaultDateFormat = "dd-MMM-yyyy";
    public const string DefaultTimeZone = "Asia/Karachi";
    /// <summary>The formats the app knows how to write (the frontend has the same list).</summary>
    public static readonly string[] DateFormats = ["dd-MMM-yyyy", "dd MMM yyyy", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "dd.MM.yyyy"];

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<GeneralSettings> GetAsync(CancellationToken ct = default)
    {
        var p = await db.CompanyProfiles.AsNoTracking().Select(x => new { x.DateFormat, x.TimeZone, x.Use12Hour }).FirstOrDefaultAsync(ct);
        return new GeneralSettings(p?.DateFormat ?? DefaultDateFormat, p?.TimeZone ?? DefaultTimeZone, p?.Use12Hour ?? false);
    }

    public Task<GeneralSettings> SaveAsync(GeneralSettings input, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (!DateFormats.Contains(input.DateFormat))
            throw ProblemException.BadRequest("settings_invalid", "Choose one of the date formats.");
        if (string.IsNullOrWhiteSpace(input.TimeZone) || !TimeZoneInfo.TryFindSystemTimeZoneById(input.TimeZone, out _))
            throw ProblemException.BadRequest("settings_invalid", "Choose a time zone from the list.");
        var p = await db.CompanyProfiles.FirstOrDefaultAsync(ct);
        if (p is null)
        {
            p = new CompanyProfile { TenantId = TenantId };   // the key is the tenant: set it, or EF makes one up
            db.CompanyProfiles.Add(p);
        }
        (p.DateFormat, p.TimeZone, p.Use12Hour) = (input.DateFormat, input.TimeZone, input.Use12Hour);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.GeneralSettingsChanged, TenantId, tenant.UserId ?? Guid.Empty, "CompanyProfile", TenantId, input), ct);
        return input;
    }, ct);
}
