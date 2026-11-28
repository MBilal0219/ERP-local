using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EAS.PropertyERP.Infrastructure.Jobs;

/// <summary>Identity used for work done by background jobs (audit UserId). Not a login.</summary>
public static class SystemUser
{
    public static readonly Guid Id = new("00000000-0000-0000-0000-00000000005e");
}

/// <summary>
/// Base for tenant-aware Hangfire jobs (M01 §4.6). Every job method takes <c>Guid tenantId</c> as its first
/// parameter and does ALL work inside <see cref="RunInTenantAsync"/>: a fresh DI scope whose tenant context is
/// set before any data access (named filter + SaveChanges stamping + RLS apply). Suspended/closed tenants are
/// skipped. Jobs must be idempotent (Hangfire retries).
/// </summary>
public abstract class TenantJob(IServiceScopeFactory scopes, ILogger logger)
{
    protected async Task RunInTenantAsync(Guid tenantId, Func<IServiceProvider, Task> work, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await db.Tenants.Where(t => t.Id == tenantId).Select(t => (TenantStatus?)t.Status).FirstOrDefaultAsync(ct);
        if (status != TenantStatus.Active)
        {
            logger.LogInformation("Job {Job} skipped for tenant {TenantId}: tenant is {Status}.", GetType().Name, tenantId, status?.ToString() ?? "missing");
            return;
        }

        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, SystemUser.Id);
        await work(scope.ServiceProvider);
    }
}
