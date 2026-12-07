using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EAS.PropertyERP.Modules.Company.ModuleSwitches;

/// <summary>
/// Startup, every environment: each tenant marked ReceivesNewModules (EAS's own testing tenant) gets every available
/// module it has never had a switch for. A deploy that makes a module available therefore lands it there first; the
/// super admin then switches it on for client tenants by hand. Modules switched off by hand stay off.
/// </summary>
public sealed class NewModulesSync(IServiceScopeFactory scopes, ILogger<NewModulesSync> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        List<Guid> tenantIds;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
            {
                logger.LogWarning("New modules sync skipped: database has pending migrations.");
                return;
            }
            tenantIds = await db.Tenants.Where(t => t.ReceivesNewModules && t.DeletedAt == null).Select(t => t.Id).ToListAsync(ct);
        }

        foreach (var tenantId in tenantIds)
        {
            await using var scope = scopes.CreateAsyncScope();
            var changed = await scope.ServiceProvider.GetRequiredService<ModuleSwitchService>()
                .EnableAvailableAsync(tenantId, onlyUndecided: true, ct);
            if (changed.Count > 0)
                logger.LogInformation("New modules switched on for tenant {TenantId}: {Modules}.", tenantId, string.Join(", ", changed));
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
