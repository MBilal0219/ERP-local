using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Sales;

/// <summary>The company's sales rules (eas-accounts' Sales Control): credit limit and below cost warn or stop; the default price list.</summary>
public sealed class SalesSettingsService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<SalesSettingsItem> GetAsync(CancellationToken ct = default)
    {
        var s = await db.SalesSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new SalesSettings();
        return new SalesSettingsItem(s.CreditLimit, s.BelowCost, s.DefaultPriceList, s.PolicyAllowManualRate, s.ReturnWithoutInvoice);
    }

    public Task<SalesSettingsItem> SaveAsync(SalesSettingsItem input, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (!Enum.IsDefined(input.CreditLimit) || !Enum.IsDefined(input.BelowCost) || !Enum.IsDefined(input.DefaultPriceList))
            throw ProblemException.BadRequest(SalesErrors.Invalid, "Choose warn or stop for each rule, and a price list.");
        var s = await db.SalesSettings.FirstOrDefaultAsync(ct);
        if (s is null)
        {
            s = new SalesSettings { TenantId = TenantId };   // the key is the tenant: set it, or EF makes one up
            db.SalesSettings.Add(s);
        }
        (s.CreditLimit, s.BelowCost, s.DefaultPriceList, s.PolicyAllowManualRate, s.ReturnWithoutInvoice) =
            (input.CreditLimit, input.BelowCost, input.DefaultPriceList, input.PolicyAllowManualRate, input.ReturnWithoutInvoice);
        (s.UpdatedAt, s.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.SalesSettingsChanged, TenantId, tenant.UserId ?? Guid.Empty, "SalesSettings", TenantId, input), ct);
        return input;
    }, ct);
}
