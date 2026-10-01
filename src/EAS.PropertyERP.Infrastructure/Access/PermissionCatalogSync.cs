using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EAS.PropertyERP.Infrastructure.Access;

/// <summary>
/// Startup: writes Permissions.All into the Permissions table. Codes that are NEW since the last start are
/// added to the Admin (all new) and Viewer (new *.View) system roles of every existing tenant (M03 §4).
/// Existing grants are never re-added, so an owner's deliberate removals stick.
/// </summary>
public sealed class PermissionCatalogSync(IServiceScopeFactory scopes, ILogger<PermissionCatalogSync> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
        {
            logger.LogWarning("Permission catalog sync skipped: database has pending migrations.");
            return;
        }

        var existing = await db.Permissions.ToDictionaryAsync(p => p.Code, ct);
        var firstInstall = existing.Count == 0;
        var added = new List<string>();
        foreach (var definition in Permissions.All)
        {
            if (existing.TryGetValue(definition.Code, out var row))
            {
                row.Module = definition.Module;
                row.Description = definition.Description;
                continue;
            }
            db.Permissions.Add(new Permission { Code = definition.Code, Module = definition.Module, Description = definition.Description });
            added.Add(definition.Code);
        }
        await db.SaveChangesAsync(ct);

        if (added.Count > 0 && !firstInstall) await BackfillSystemRolesAsync(added, ct);
        if (added.Count > 0) logger.LogInformation("Permission catalog: {Count} new permission(s) synced.", added.Count);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    private async Task BackfillSystemRolesAsync(IReadOnlyCollection<string> added, CancellationToken ct)
    {
        List<Guid> tenantIds;
        await using (var scope = scopes.CreateAsyncScope())
            tenantIds = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Tenants.Select(t => t.Id).ToListAsync(ct);

        var viewerAdds = added.Where(c => Permissions.All.First(p => p.Code == c).Action == "View").ToList();
        foreach (var tenantId in tenantIds)
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, Guid.Empty);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var roles = await db.Roles.Where(r => r.IsSystem).ToListAsync(ct);

            foreach (var role in roles)
            {
                var codes = role.NormalizedName switch
                {
                    "ADMIN" => added,
                    "VIEWER" => viewerAdds,
                    _ => [],
                };
                foreach (var code in codes)
                    db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionCode = code });
            }
            await db.SaveChangesAsync(ct);
        }
        logger.LogInformation("Permission catalog: backfilled system roles of {Count} tenant(s).", tenantIds.Count);
    }
}
