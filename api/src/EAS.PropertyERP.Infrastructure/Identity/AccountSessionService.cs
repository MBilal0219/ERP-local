using System.Net;
using System.Net.Sockets;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>One signed-in device of the current user (M02 §6.5a "My sessions").</summary>
public sealed record AccountSession(
    Guid Id,
    bool Current,
    string Kind,              // desktop | mobile | tablet | unknown
    string? Browser,
    string? Os,
    string? Ip,
    bool Local,               // same network as the server (loopback / private range)
    string Workspace,         // organization name, or "EAS Platform"
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt);

/// <summary>
/// The "Sessions" screen of the account section (pattern from nexa-bee SES-4/5/6): every device signed in to the
/// account, the current one first and marked; sign out any other one, or all the others at once. Revocation is
/// immediate — every request checks the session (AuthStateCache) and the signed-out device hears it on the live hub.
/// Only the caller's own sessions are ever listed or revoked.
/// </summary>
public sealed class AccountSessionService(AppDbContext db, SessionService sessions, IAuditLogger audit, IClock clock)
{
    public async Task<IReadOnlyList<AccountSession>> ListAsync(Guid userId, Guid currentSessionId, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var rows = await db.AuthSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .ToListAsync(ct);
        var tenantIds = rows.Where(r => r.TenantId != null).Select(r => r.TenantId!.Value).Distinct().ToList();
        var names = await db.Tenants.AsNoTracking().IgnoreQueryFilters()
            .Where(t => tenantIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        return rows
            .Select(r =>
            {
                var device = DeviceDescription.Parse(r.UserAgent);
                return new AccountSession(
                    r.Id, r.Id == currentSessionId, device.Kind, device.Browser, device.Os,
                    PlainAddress(r.CreatedByIp), IsLocalAddress(r.CreatedByIp),
                    r.TenantId is { } tid ? names.GetValueOrDefault(tid, "Organization") : "EAS Platform",
                    r.CreatedAt, r.LastSeenAt);
            })
            .OrderByDescending(s => s.Current)
            .ThenByDescending(s => s.LastSeenAt)
            .ToList();
    }

    /// <summary>Signs one OTHER device out. The current device uses "Sign out" (logout) instead.</summary>
    public async Task RevokeAsync(Guid userId, Guid currentSessionId, Guid? currentTenantId, Guid sessionId, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var owned = sessionId != currentSessionId && await db.AuthSessions.AnyAsync(
            s => s.Id == sessionId && s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now, ct);
        if (!owned) throw new ProblemException(404, AuthErrors.SessionNotFound, "That session is not active.");

        await sessions.RevokeAsync(sessionId, "signed_out_from_other_device", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.SessionRevoked, currentTenantId, userId, "AuthSession", sessionId), ct);
    }

    /// <summary>Signs every other device out; the current one stays signed in. Returns how many ended.</summary>
    public async Task<int> RevokeOthersAsync(Guid userId, Guid currentSessionId, Guid? currentTenantId, CancellationToken ct = default)
    {
        var count = await sessions.RevokeOthersAsync(userId, currentSessionId, "signed_out_from_other_device", ct);
        if (count > 0)
            await audit.WriteAsync(new AuditEntry(AuditActions.SessionsRevokedOthers, currentTenantId, userId, "AuthSession", null,
                new { count }), ct);
        return count;
    }

    /// <summary>"::ffff:1.2.3.4" → "1.2.3.4".</summary>
    public static string? PlainAddress(string? ip) =>
        IPAddress.TryParse(ip, out var address) && address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : ip;

    /// <summary>Loopback, private, link-local or unique-local: a device on the server's own network.</summary>
    public static bool IsLocalAddress(string? ip)
    {
        if (!IPAddress.TryParse(PlainAddress(ip), out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }
}

/// <summary>
/// What the sessions list shows for a device: "Chrome on Windows", plus desktop / mobile / tablet. Parsed from the
/// stored user agent at read time, so a better parser improves old sessions too. Display only — never security.
/// </summary>
public sealed record DeviceDescription(string Kind, string? Browser, string? Os)
{
    public static DeviceDescription Parse(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return new("unknown", null, null);

        var os =
            Has(ua, "Windows") ? "Windows" :
            Has(ua, "iPhone") ? "iOS" :
            Has(ua, "iPad") ? "iPadOS" :
            Has(ua, "Android") ? "Android" :
            Has(ua, "CrOS") ? "ChromeOS" :
            Has(ua, "Mac OS") ? "macOS" :
            Has(ua, "Linux") ? "Linux" : null;

        var browser =
            Has(ua, "Edg/") || Has(ua, "EdgA/") || Has(ua, "EdgiOS/") ? "Edge" :
            Has(ua, "OPR/") || Has(ua, "Opera") ? "Opera" :
            Has(ua, "SamsungBrowser/") ? "Samsung Internet" :
            Has(ua, "Firefox/") || Has(ua, "FxiOS/") ? "Firefox" :
            Has(ua, "Chrome/") || Has(ua, "CriOS/") ? "Chrome" :
            Has(ua, "Safari/") ? "Safari" : null;

        var kind =
            Has(ua, "iPad") || Has(ua, "Tablet") || (Has(ua, "Android") && !Has(ua, "Mobile")) ? "tablet" :
            Has(ua, "Mobile") || Has(ua, "iPhone") ? "mobile" :
            os is not null ? "desktop" : "unknown";

        return new(kind, browser, os);
    }

    private static bool Has(string ua, string value) => ua.Contains(value, StringComparison.OrdinalIgnoreCase);
}
