using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Infrastructure.Modules;

/// <summary>Cached "which modules are on" lookup (10 min). Codes that left the catalog are ignored.</summary>
public sealed class TenantModules(IMemoryCache cache, IServiceScopeFactory scopes) : ITenantModules
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlySet<string>> EnabledAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(Key(tenantId), out IReadOnlySet<string>? cached)) return cached!;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var codes = await db.TenantModules.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.IsEnabled).Select(m => m.ModuleCode).ToListAsync(ct);
        IReadOnlySet<string> result = codes.Where(c => ErpModules.Find(c) is not null).ToHashSet();
        cache.Set(Key(tenantId), result, Ttl);
        return result;
    }

    public async Task<bool> IsEnabledAsync(Guid tenantId, string moduleCode, CancellationToken ct = default) =>
        (await EnabledAsync(tenantId, ct)).Contains(moduleCode);

    public void Invalidate(Guid tenantId) => cache.Remove(Key(tenantId));

    private static string Key(Guid tenantId) => $"mod:{tenantId}";
}
