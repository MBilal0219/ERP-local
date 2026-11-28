using System.Collections.Concurrent;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace EAS.PropertyERP.Infrastructure.Identity;

public sealed record UserAuthState(bool IsActive, bool IsPlatformAdmin, int TokenVersion);

public sealed record MembershipState(bool IsActive, bool IsOwner, TenantStatus TenantStatus, string TenantName);

/// <summary>
/// Per-request auth checks without a DB hit on every call (M01 §4.2, M02 §5):
/// user state (active, TokenVersion) and membership 2 min; session-active 20 s.
/// Every revoking action invalidates synchronously, so revocation is effective on the next request.
/// Single-process cache (IMemoryCache) — the app runs as one IIS instance.
/// </summary>
public sealed class AuthStateCache(IMemoryCache cache, IServiceScopeFactory scopes, IClock clock)
{
    private static readonly TimeSpan UserTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MembershipTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SessionActiveTtl = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SessionRevokedTtl = TimeSpan.FromMinutes(20);

    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _tenantTokens = new();

    public async Task<UserAuthState?> GetUserAsync(Guid userId, CancellationToken ct = default)
    {
        var key = UserKey(userId);
        if (cache.TryGetValue(key, out UserAuthState? state)) return state;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        state = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserAuthState(u.IsActive, u.IsPlatformAdmin, u.TokenVersion))
            .FirstOrDefaultAsync(ct);

        if (state is not null) cache.Set(key, state, UserTtl);
        return state;
    }

    public async Task<MembershipState?> GetMembershipAsync(Guid tenantId, Guid userId, CancellationToken ct = default)
    {
        var key = MembershipKey(tenantId, userId);
        if (cache.TryGetValue(key, out MembershipState? state)) return state;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        state = await (
                from m in db.TenantMemberships.AsNoTracking()
                join t in db.Tenants.AsNoTracking() on m.TenantId equals t.Id
                where m.TenantId == tenantId && m.UserId == userId
                select new MembershipState(m.IsActive, m.IsOwner, t.Status, t.Name))
            .FirstOrDefaultAsync(ct);

        if (state is not null)
        {
            var tenantToken = _tenantTokens.GetOrAdd(tenantId, _ => new CancellationTokenSource());
            cache.Set(key, state, new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(MembershipTtl)
                .AddExpirationToken(new CancellationChangeToken(tenantToken.Token)));
        }
        return state;
    }

    public async Task<bool> IsSessionActiveAsync(Guid sessionId, CancellationToken ct = default)
    {
        var key = SessionKey(sessionId);
        if (cache.TryGetValue(key, out bool active)) return active;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.UtcNow;
        active = await db.AuthSessions.AsNoTracking()
            .AnyAsync(s => s.Id == sessionId && s.RevokedAt == null && s.ExpiresAt > now, ct);

        cache.Set(key, active, active ? SessionActiveTtl : SessionRevokedTtl);
        return active;
    }

    public void MarkSessionRevoked(Guid sessionId) => cache.Set(SessionKey(sessionId), false, SessionRevokedTtl);

    public void InvalidateUser(Guid userId) => cache.Remove(UserKey(userId));

    public void InvalidateMembership(Guid tenantId, Guid userId) => cache.Remove(MembershipKey(tenantId, userId));

    /// <summary>Tenant suspended/reactivated → drop every cached membership of that tenant.</summary>
    public void InvalidateTenant(Guid tenantId)
    {
        if (_tenantTokens.TryRemove(tenantId, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private static string UserKey(Guid userId) => $"auth:user:{userId}";
    private static string MembershipKey(Guid tenantId, Guid userId) => $"auth:mem:{tenantId}:{userId}";
    private static string SessionKey(Guid sessionId) => $"auth:sid:{sessionId}";
}
