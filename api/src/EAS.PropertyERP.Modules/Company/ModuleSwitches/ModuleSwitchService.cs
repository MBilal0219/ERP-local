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

        IReadOnlyList<string> changed;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // Activation handlers write tenant-owned rows, so this scope runs in the tenant's own context.
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, actor);
            var tenantDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var activator = scope.ServiceProvider.GetRequiredService<ModuleActivator>();
            await using var tx = await tenantDb.Database.BeginTransactionAsync(ct);
            if (enabled)
            {
                if (ErpModules.WithDependencies(code).Select(c => ErpModules.Find(c)!).FirstOrDefault(m => !m.IsAvailable) is { } missing)
                    throw new ProblemException(409, CompanyErrors.ModuleNotAvailable, $"{missing.Name} is not available yet.");
                changed = await activator.EnableAsync(tenantId, [code], actor, ct);
            }
            else
            {
                var dependents = ErpModules.DependentsOf(code);
                var blocking = await tenantDb.TenantModules
                    .Where(m => m.TenantId == tenantId && m.IsEnabled && dependents.Contains(m.ModuleCode))
                    .Select(m => m.ModuleCode).ToListAsync(ct);
                if (blocking.Count > 0)
                    throw new ProblemException(409, CompanyErrors.ModuleRequired,
                        $"{module.Name} is needed by: {string.Join(", ", blocking.Select(b => ErpModules.Find(b)?.Name ?? b))}. Switch those off first.");
                changed = await activator.DisableAsync(tenantId, code, actor, ct) ? [code] : [];
            }
            // Before the commit publishes the live event, so the first re-read already sees the new state.
            Invalidate(tenantId);
            await tx.CommitAsync(ct);
        }
        Invalidate(tenantId);
        if (changed.Count == 0) return;

        await audit.WriteAsync(new AuditEntry(enabled ? AuditActions.ModuleEnabled : AuditActions.ModuleDisabled, null, actor,
            "Tenant", tenantId, new { modules = changed }, SubjectTenantId: tenantId), ct);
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
