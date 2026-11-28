using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>
/// AuthSession = refresh-token family (sid). Starts sessions, rotates refresh tokens with
/// reuse detection + multi-tab grace window (M02 §5, decisions Q2/Q4), and revokes sessions.
/// </summary>
public sealed class SessionService(
    AppDbContext db,
    TokenService tokens,
    AuthStateCache authCache,
    IAuditLogger audit,
    ILiveNotifier live,
    IClock clock,
    IOptions<AuthOptions> options,
    ILogger<SessionService> logger)
{
    private readonly AuthOptions _options = options.Value;

    public async Task<SessionTokens> StartAsync(AppUser user, Guid? tenantId, RequestInfo request, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var ua = UserAgentParser.Parse(request.UserAgent);
        var session = new AuthSession
        {
            Id = Uuid.New(),
            UserId = user.Id,
            TenantId = tenantId,
            TokenVersion = user.TokenVersion,
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.AddDays(_options.SessionAbsoluteDays),
            CreatedByIp = Truncate(request.Ip, 64),
            UserAgent = Truncate(request.UserAgent, 512),
            DeviceType = ua.DeviceType,
            Platform = ua.Platform,
            Browser = ua.Browser,
        };
        db.AuthSessions.Add(session);
        var refresh = NewRefreshToken(session, now, out var rawRefresh);
        db.RefreshTokens.Add(refresh);
        await db.SaveChangesAsync(ct);

        var access = tokens.CreateSessionToken(user, session.Id, tenantId);
        return new SessionTokens(access.Token, access.ExpiresAt, rawRefresh, refresh.ExpiresAt, session.Id);
    }

    public async Task<SessionTokens> RefreshAsync(string rawRefreshToken, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var hash = SecureToken.Hash(rawRefreshToken);
        var token = await db.RefreshTokens.Include(t => t.AuthSession).FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
            ?? throw Invalid();
        var session = token.AuthSession;

        if (token.UsedAt is not null) await HandleReuseAsync(token, now, ct);
        if (token.RevokedAt is not null || token.ExpiresAt <= now || !session.IsActive(now)) throw Invalid();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == session.UserId, ct) ?? throw Invalid();
        if (!user.IsActive || user.TokenVersion != session.TokenVersion) throw Invalid();
        await EnsureSessionScopeStillAllowedAsync(user, session, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var replacement = NewRefreshToken(session, now, out var rawNew);

        // Atomic "mark used": if a concurrent request already rotated this token, 0 rows change.
        var rotated = await db.RefreshTokens
            .Where(t => t.Id == token.Id && t.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now).SetProperty(t => t.ReplacedById, replacement.Id), ct);
        if (rotated == 0)
        {
            await tx.RollbackAsync(ct);
            throw ProblemException.Unauthorized(AuthErrors.RefreshRace, "Session is being refreshed in another tab. Retry.");
        }

        db.RefreshTokens.Add(replacement);
        session.LastSeenAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var access = tokens.CreateSessionToken(user, session.Id, session.TenantId);
        return new SessionTokens(access.Token, access.ExpiresAt, rawNew, replacement.ExpiresAt, session.Id);
    }

    public async Task RevokeAsync(Guid sessionId, string reason, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var userId = await db.AuthSessions.Where(s => s.Id == sessionId).Select(s => (Guid?)s.UserId).FirstOrDefaultAsync(ct);
        await db.AuthSessions
            .Where(s => s.Id == sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.RevocationReason, reason), ct);
        authCache.MarkSessionRevoked(sessionId);
        if (userId is { } owner) await AnnounceEndedAsync(owner, [sessionId], ct);
    }

    /// <summary>"Sign out all other devices": every active session of the user except <paramref name="keepSessionId"/>.</summary>
    public Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken ct = default) =>
        RevokeWhereAsync(userId, null, reason, ct, keepSessionId);

    public Task RevokeAllForUserAsync(Guid userId, string reason, CancellationToken ct = default) =>
        RevokeWhereAsync(userId, null, reason, ct);

    /// <summary>E.g. membership deactivated: end the user's sessions in that tenant only.</summary>
    public Task RevokeAllForUserInTenantAsync(Guid userId, Guid tenantId, string reason, CancellationToken ct = default) =>
        RevokeWhereAsync(userId, tenantId, reason, ct);

    private async Task<int> RevokeWhereAsync(Guid userId, Guid? tenantId, string reason, CancellationToken ct, Guid? exceptSessionId = null)
    {
        var now = clock.UtcNow;
        var ids = await db.AuthSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null && (tenantId == null || s.TenantId == tenantId)
                        && (exceptSessionId == null || s.Id != exceptSessionId))
            .Select(s => s.Id)
            .ToListAsync(ct);
        if (ids.Count == 0) return 0;
        await db.AuthSessions
            .Where(s => ids.Contains(s.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.RevocationReason, reason), ct);
        foreach (var id in ids) authCache.MarkSessionRevoked(id);
        await AnnounceEndedAsync(userId, ids, ct);
        return ids.Count;
    }

    /// <summary>
    /// Bulk updates bypass the change tracker (and so LiveChangesInterceptor): tell the user's open screens directly.
    /// A signed-out device re-reads /me, gets 401 session_revoked and returns to the login page at once.
    /// </summary>
    private Task AnnounceEndedAsync(Guid userId, IReadOnlyList<Guid> sessionIds, CancellationToken ct) =>
        live.PublishToUserAsync(userId, LiveTopics.SessionsChanged, sessionIds, ct);

    private async Task HandleReuseAsync(RefreshToken token, DateTimeOffset now, CancellationToken ct)
    {
        var session = token.AuthSession;
        var withinGrace = now - token.UsedAt!.Value <= TimeSpan.FromSeconds(_options.RefreshRaceGraceSeconds);
        if (withinGrace && session.IsActive(now))
            throw ProblemException.Unauthorized(AuthErrors.RefreshRace, "Session is being refreshed in another tab. Retry.");

        if (session.RevokedAt is null)
        {
            logger.LogWarning("Refresh token reuse detected; revoking session {SessionId}", session.Id);
            token.ReuseDetectedAt = now;
            await db.SaveChangesAsync(ct);
            await RevokeAsync(session.Id, "reuse_detected", ct);
            await audit.WriteAsync(new AuditEntry(AuditActions.RefreshReuseDetected, session.TenantId, session.UserId,
                "AuthSession", session.Id), ct);
        }
        throw ProblemException.Unauthorized(AuthErrors.TokenReused, "Session ended for security reasons. Please log in again.");
    }

    private async Task EnsureSessionScopeStillAllowedAsync(AppUser user, AuthSession session, CancellationToken ct)
    {
        if (session.TenantId is not { } tenantId)
        {
            if (!user.IsPlatformAdmin) throw Invalid();
            return;
        }

        var state = await (
                from m in db.TenantMemberships
                join t in db.Tenants on m.TenantId equals t.Id
                where m.TenantId == tenantId && m.UserId == user.Id
                select new { m.IsActive, t.Status })
            .FirstOrDefaultAsync(ct);
        if (state is null || !state.IsActive)
            throw ProblemException.Unauthorized(AuthErrors.MembershipInactive, "Your access to this organization is no longer active.");
        if (state.Status != TenantStatus.Active)
            throw ProblemException.Unauthorized(AuthErrors.TenantSuspended, "This organization is currently suspended.");
    }

    private RefreshToken NewRefreshToken(AuthSession session, DateTimeOffset now, out string raw)
    {
        raw = SecureToken.Generate();
        var natural = now.AddDays(_options.RefreshTokenDays);
        return new RefreshToken
        {
            Id = Uuid.New(),
            AuthSessionId = session.Id,
            TokenHash = SecureToken.Hash(raw),
            CreatedAt = now,
            ExpiresAt = natural < session.ExpiresAt ? natural : session.ExpiresAt,
        };
    }

    private static ProblemException Invalid() =>
        ProblemException.Unauthorized(AuthErrors.RefreshInvalid, "Session expired. Please log in again.");

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
