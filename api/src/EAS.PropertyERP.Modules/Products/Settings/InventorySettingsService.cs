using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Settings;

public sealed record InventorySettingsItem(
    bool VariantsEnabled, bool ItemImageEnabled, bool AlternateBarcodeEnabled, bool BatchExpiryEnabled, bool ExpiryRequired,
    bool AutoSelectNearestExpiry = true, bool BlockExpiredBatches = true, int NearExpiryDays = 30);

/// <summary>The company's inventory switches: which item master parts show, and whether a new batch needs its expiry.</summary>
public sealed class InventorySettingsService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<InventorySettingsItem> GetAsync(CancellationToken ct = default) =>
        ToItem(await db.InventorySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new InventorySettings());

    public Task<InventorySettingsItem> SaveAsync(InventorySettingsItem input, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var s = await db.InventorySettings.FirstOrDefaultAsync(ct);
        if (s is null)
        {
            s = new InventorySettings { TenantId = TenantId };   // the key is the tenant: set it, or EF makes one up
            db.InventorySettings.Add(s);
        }
        s.VariantsEnabled = input.VariantsEnabled;
        s.ItemImageEnabled = input.ItemImageEnabled;
        s.AlternateBarcodeEnabled = input.AlternateBarcodeEnabled;
        s.BatchExpiryEnabled = input.BatchExpiryEnabled;
        s.ExpiryRequired = input.BatchExpiryEnabled && input.ExpiryRequired;   // no expiry field, nothing to require
        if (input.NearExpiryDays is < 1 or > 365)
            throw ProblemException.BadRequest("inventory_settings_invalid", "Near expiry is 1 to 365 days.");
        (s.AutoSelectNearestExpiry, s.BlockExpiredBatches, s.NearExpiryDays) = (input.AutoSelectNearestExpiry, input.BlockExpiredBatches, input.NearExpiryDays);
        (s.UpdatedAt, s.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        var saved = ToItem(s);
        await audit.WriteAsync(new AuditEntry(AuditActions.InventorySettingsChanged, TenantId, tenant.UserId ?? Guid.Empty, "InventorySettings", TenantId, saved), ct);
        return saved;
    }, ct);

    private static InventorySettingsItem ToItem(InventorySettings s) =>
        new(s.VariantsEnabled, s.ItemImageEnabled, s.AlternateBarcodeEnabled, s.BatchExpiryEnabled, s.ExpiryRequired,
            s.AutoSelectNearestExpiry, s.BlockExpiredBatches, s.NearExpiryDays);
}
