using System.Collections.Concurrent;
using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace EAS.PropertyERP.Infrastructure.Access;

/// <summary>Singleton cache state: "perm:{tenantId}:{userId}" (5 min) + one change token per tenant.</summary>
public sealed class PermissionCache(IMemoryCache cache)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _tenantTokens = new();

    public bool TryGet(Guid tenantId, Guid userId, out IReadOnlySet<string>? permissions) =>
        cache.TryGetValue(Key(tenantId, userId), out permissions);

    public void Set(Guid tenantId, Guid userId, IReadOnlySet<string> permissions)
    {
        var token = _tenantTokens.GetOrAdd(tenantId, _ => new CancellationTokenSource()).Token;
        cache.Set(Key(tenantId, userId), permissions, new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(Ttl)
            .AddExpirationToken(new CancellationChangeToken(token)));
    }

    public void InvalidateUser(Guid tenantId, Guid userId) => cache.Remove(Key(tenantId, userId));

    public void InvalidateTenant(Guid tenantId)
    {
        if (_tenantTokens.TryRemove(tenantId, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private static string Key(Guid tenantId, Guid userId) => $"perm:{tenantId}:{userId}";
}

/// <summary>
/// M03 §5.1: Owner → every catalog permission (including codes added later); otherwise the union of the
/// user's role permissions in the CURRENT tenant. Inactive membership → nothing. Permissions of a module that is
/// off for the tenant are never granted, to anyone (ERP module 02 §2).
/// </summary>
public sealed class PermissionService(
    AppDbContext db, ITenantContext tenant, AuthStateCache authState, ITenantModules modules, PermissionCache cache)
    : IPermissionService
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    public async Task<IReadOnlySet<string>> GetAsync(Guid tenantId, Guid userId, CancellationToken ct = default)
    {
        if (tenant.TenantId != tenantId)
            throw new InvalidOperationException("Permissions can only be resolved for the request's own tenant.");
        if (cache.TryGet(tenantId, userId, out var cached)) return cached!;

        var enabled = await modules.EnabledAsync(tenantId, ct);
        var membership = await authState.GetMembershipAsync(tenantId, userId, ct);
        IReadOnlySet<string> result;
        if (membership is not { IsActive: true }) result = None;
        else if (membership.IsOwner) result = Permissions.All.Select(p => p.Code).Where(c => Permissions.IsAvailable(c, enabled)).ToHashSet();
        else
        {
            var codes = await (
                    from ur in db.UserRoles
                    join rp in db.RolePermissions on new { ur.TenantId, ur.RoleId } equals new { rp.TenantId, rp.RoleId }
                    where ur.UserId == userId
                    select rp.PermissionCode)
                .Distinct()
                .ToListAsync(ct);
            // ERP module 02b: per-user Grant adds, Deny takes away (and wins over every role).
            var overrides = await db.UserPermissionOverrides
                .Where(o => o.UserId == userId)
                .Select(o => new { o.PermissionCode, o.Effect })
                .ToListAsync(ct);
            var set = codes.ToHashSet();
            set.UnionWith(overrides.Where(o => o.Effect == PermissionEffect.Grant).Select(o => o.PermissionCode));
            set.ExceptWith(overrides.Where(o => o.Effect == PermissionEffect.Deny).Select(o => o.PermissionCode));
            result = set.Where(c => Permissions.IsAvailable(c, enabled)).ToHashSet();
        }

        cache.Set(tenantId, userId, result);
        return result;
    }

    public async Task<bool> HasAsync(Guid tenantId, Guid userId, string permission, CancellationToken ct = default) =>
        (await GetAsync(tenantId, userId, ct)).Contains(permission);

    public void InvalidateUser(Guid tenantId, Guid userId) => cache.InvalidateUser(tenantId, userId);

    public void InvalidateTenant(Guid tenantId) => cache.InvalidateTenant(tenantId);
}
