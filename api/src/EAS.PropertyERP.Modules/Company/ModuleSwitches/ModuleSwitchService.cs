using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Modules;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Company.Branches;
using EAS.PropertyERP.Modules.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Company.ModuleSwitches;

public sealed record ModuleSwitch(
    string Code, string Name, string Description, IReadOnlyList<string> DependsOn, IReadOnlyList<string> RequiredBy, bool IsAvailable, bool IsEnabled, DateTimeOffset? ChangedAt);

/// <summary>
/// Super admin: modules of one tenant. On: the module and everything it depends on, in one transaction, then its
/// activation handlers (ACCOUNTS seeds the chart of accounts). Off: refused while another enabled module needs it;
/// never deletes data.
/// </summary>
public sealed class ModuleSwitchService(
    AppDbContext db, IServiceScopeFactory scopes, ITenantContext context, ITenantModules modules, IPermissionService permissions, IAuditLogger audit)
{
    public async Task<IReadOnlyList<ModuleSwitch>> ListAsync(Guid tenantId, CancellationToken ct = default)
    {
        await EnsureTenantAsync(tenantId, ct);
        var rows = await db.TenantModules.AsNoTracking().Where(m => m.TenantId == tenantId).ToDictionaryAsync(m => m.ModuleCode, ct);
        return ErpModules.All.Select(m =>
        {
            var row = rows.GetValueOrDefault(m.Code);
            return new ModuleSwitch(m.Code, m.Name, m.Description, m.DependsOn, ErpModules.DependentsOf(m.Code), m.IsAvailable,
                row?.IsEnabled ?? false, row?.ChangedAt);
        }).ToList();
    }

    public async Task SetAsync(Guid tenantId, string code, bool enabled, CancellationToken ct = default)
    {
        await EnsureTenantAsync(tenantId, ct);
        code = code.Trim().ToUpperInvariant();
        var module = ErpModules.Find(code) ?? throw ProblemException.NotFound(CompanyErrors.ModuleUnknown, "Unknown module.");
        var actor = context.UserId ?? Guid.Empty;

        var changed = await InTenantAsync(tenantId, actor, async (tenantDb, activator) =>
        {
            if (enabled)
            {
                if (ErpModules.WithDependencies(code).Select(c => ErpModules.Find(c)!).FirstOrDefault(m => !m.IsAvailable) is { } missing)
                    throw new ProblemException(409, CompanyErrors.ModuleNotAvailable, $"{missing.Name} is not available yet.");
                return await activator.EnableAsync(tenantId, [code], actor, ct);
            }
            var dependents = ErpModules.DependentsOf(code);
            var blocking = await tenantDb.TenantModules
                .Where(m => m.TenantId == tenantId && m.IsEnabled && dependents.Contains(m.ModuleCode))
                .Select(m => m.ModuleCode).ToListAsync(ct);
            if (blocking.Count > 0)
                throw new ProblemException(409, CompanyErrors.ModuleRequired,
                    $"{module.Name} is needed by: {string.Join(", ", blocking.Select(b => ErpModules.Find(b)?.Name ?? b))}. Switch those off first.");
            return await activator.DisableAsync(tenantId, code, actor, ct) ? [code] : [];
        }, ct);
        if (changed.Count == 0) return;

        await audit.WriteAsync(new AuditEntry(enabled ? AuditActions.ModuleEnabled : AuditActions.ModuleDisabled, null, actor,
            "Tenant", tenantId, new { modules = changed }, SubjectTenantId: tenantId), ct);
    }

    /// <summary>
    /// The universal (testing) tenant switch. On: every available module is switched on now, including ones switched
    /// off by hand. From then on <see cref="EnableAvailableAsync"/> runs at every start (NewModulesSync).
    /// Off: nothing is switched off; new modules simply stop arriving.
    /// </summary>
    public async Task SetReceivesNewModulesAsync(Guid tenantId, bool receives, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && t.DeletedAt == null, ct)
            ?? throw ProblemException.NotFound(PlatformErrors.TenantNotFound, "Tenant not found.");
        if (tenant.ReceivesNewModules == receives) return;
        tenant.ReceivesNewModules = receives;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ReceivesNewModulesChanged, null, context.UserId ?? Guid.Empty,
            "Tenant", tenantId, new { receives }, SubjectTenantId: tenantId), ct);
        if (receives) await EnableAvailableAsync(tenantId, onlyUndecided: false, ct);
    }

    /// <summary>
    /// Switches on the available modules a tenant does not have. onlyUndecided: only modules the tenant has never had a
    /// switch for, and never one that needs a module the super admin switched off by hand — so a deliberate "off" sticks.
    /// Returns the codes that changed.
    /// </summary>
    public async Task<IReadOnlyList<string>> EnableAvailableAsync(Guid tenantId, bool onlyUndecided, CancellationToken ct = default)
    {
        await EnsureTenantAsync(tenantId, ct);
        var rows = await db.TenantModules.AsNoTracking().Where(m => m.TenantId == tenantId)
            .ToDictionaryAsync(m => m.ModuleCode, m => m.IsEnabled, ct);
        var wanted = ErpModules.ToSwitchOn(rows, onlyUndecided);
        if (wanted.Count == 0) return [];

        var actor = context.UserId ?? Guid.Empty;
        var changed = await InTenantAsync(tenantId, actor, (_, activator) => activator.EnableAsync(tenantId, wanted, actor, ct), ct);
        if (changed.Count > 0)
            await audit.WriteAsync(new AuditEntry(AuditActions.ModuleEnabled, null, actor,
                "Tenant", tenantId, new { modules = changed, automatic = true }, SubjectTenantId: tenantId), ct);
        return changed;
    }

    /// <summary>
    /// Runs a switch change in the tenant's own context (activation handlers write tenant-owned rows), in one transaction,
    /// and invalidates the module and permission caches.
    /// </summary>
    private async Task<IReadOnlyList<string>> InTenantAsync(
        Guid tenantId, Guid actor, Func<AppDbContext, ModuleActivator, Task<IReadOnlyList<string>>> change, CancellationToken ct)
    {
        IReadOnlyList<string> changed;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, actor);
            var tenantDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await using var tx = await tenantDb.Database.BeginTransactionAsync(ct);
            changed = await change(tenantDb, scope.ServiceProvider.GetRequiredService<ModuleActivator>());
            // Before the commit publishes the live event, so the first re-read already sees the new state.
            Invalidate(tenantId);
            await tx.CommitAsync(ct);
        }
        Invalidate(tenantId);
        return changed;
    }

    private void Invalidate(Guid tenantId)
    {
        modules.Invalidate(tenantId);
        permissions.InvalidateTenant(tenantId);
    }

    private async Task EnsureTenantAsync(Guid tenantId, CancellationToken ct)
    {
        if (!await db.Tenants.AnyAsync(t => t.Id == tenantId && t.DeletedAt == null, ct))
            throw ProblemException.NotFound(PlatformErrors.TenantNotFound, "Tenant not found.");
    }
}
