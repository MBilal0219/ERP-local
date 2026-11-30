using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Modules;

/// <summary>
/// Writes TenantModules rows and runs the activation handlers. Runs in the TARGET tenant's context (a provisioning or
/// admin scope), inside the caller's transaction. The caller invalidates caches after commit.
/// </summary>
public sealed class ModuleActivator(AppDbContext db, IEnumerable<IModuleActivationHandler> handlers, IClock clock)
{
    /// <summary>Switches the modules and everything they depend on on. Returns the codes that changed, dependencies first.</summary>
    public async Task<IReadOnlyList<string>> EnableAsync(Guid tenantId, IEnumerable<string> codes, Guid actorUserId, CancellationToken ct)
    {
        var wanted = codes.SelectMany(ErpModules.WithDependencies).Distinct().ToList();
        var rows = await db.TenantModules.Where(m => m.TenantId == tenantId).ToDictionaryAsync(m => m.ModuleCode, ct);
        var changed = new List<string>();
        foreach (var code in wanted)
        {
            if (rows.TryGetValue(code, out var row))
            {
                if (row.IsEnabled) continue;
                (row.IsEnabled, row.ChangedAt, row.ChangedByUserId) = (true, clock.UtcNow, actorUserId);
            }
            else
            {
                db.TenantModules.Add(new TenantModule
                {
                    TenantId = tenantId, ModuleCode = code, IsEnabled = true, ChangedAt = clock.UtcNow, ChangedByUserId = actorUserId,
                });
            }
            changed.Add(code);
        }
        await db.SaveChangesAsync(ct);

        foreach (var code in changed)
            foreach (var handler in handlers.Where(h => h.ModuleCode == code))
                await handler.OnEnabledAsync(tenantId, actorUserId, ct);
        return changed;
    }

    /// <summary>Switches a module off. Data is never touched.</summary>
    public async Task<bool> DisableAsync(Guid tenantId, string code, Guid actorUserId, CancellationToken ct)
    {
        var row = await db.TenantModules.FirstOrDefaultAsync(m => m.TenantId == tenantId && m.ModuleCode == code, ct);
        if (row is not { IsEnabled: true }) return false;
        (row.IsEnabled, row.ChangedAt, row.ChangedByUserId) = (false, clock.UtcNow, actorUserId);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
