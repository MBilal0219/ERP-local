using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Infrastructure.Navigation;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>Login, tenant selection/switching, logout and /me (M02 §6.1–6.4, 6.8).</summary>
public sealed class AuthService(
    AppDbContext db,
    UserManager<AppUser> users,
    CredentialVerifier credentials,
    SessionService sessions,
    TokenService tokens,
    AuthStateCache authCache,
    IAuditLogger audit,
    IPermissionService permissions,
    ITenantModules modules,
    IClock clock)
{
    public async Task<LoginResult> LoginAsync(string email, string password, RequestInfo request, CancellationToken ct = default)
    {
        AppUser user;
        try
        {
            user = await credentials.VerifyAsync(email, password);
        }
        catch (ProblemException ex) when (ex.Code == AuthErrors.InvalidCredentials)
        {
            await audit.WriteAsync(new AuditEntry(AuditActions.LoginFailure, null, null, Changes: new { email }), ct);
            throw;
        }

        // An administrator typed this password: no session until the user has chosen their own (M02 §6.7a).
        return user.MustChangePassword
            ? LoginResult.ChangePassword(tokens.CreatePasswordChangeToken(user))
            : await EnterAsync(user, request, ct);
    }

    /// <summary>First own password of an account whose password an administrator typed; then continues like a login.</summary>
    public async Task<LoginResult> FirstPasswordChangeAsync(Guid userId, int tokenVersion, string newPassword, RequestInfo request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.MustChangePassword || user.TokenVersion != tokenVersion)
            throw ProblemException.Unauthorized(AuthErrors.TokenRevoked, "Please log in again.");
        if (await users.CheckPasswordAsync(user, newPassword))
            throw ProblemException.BadRequest(AuthErrors.PasswordUnchanged, "Choose a password different from the one you were given.");

        var result = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), newPassword);
        if (!result.Succeeded) throw PasswordService.PasswordRejected(result);
        user.MustChangePassword = false;
        await users.UpdateAsync(user);
        await BumpTokenVersionAsync(user.Id, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PasswordChanged, null, user.Id, Changes: new { reason = "first_change" }), ct);
        return await EnterAsync(await ReloadUserAsync(user.Id, ct), request, ct);
    }

    /// <summary>Credentials are proven: straight in, or choose an organization.</summary>
    private async Task<LoginResult> EnterAsync(AppUser user, RequestInfo request, CancellationToken ct)
    {
        if (user.IsPlatformAdmin)
            return LoginResult.Session(await StartLoggedInSessionAsync(user, null, request, ct));

        var tenants = await ActiveTenantsAsync(user.Id, ct);
        switch (tenants.Count)
        {
            case 0:
                await audit.WriteAsync(new AuditEntry(AuditActions.LoginFailure, null, user.Id,
                    Changes: new { reason = AuthErrors.NoActiveTenant }), ct);
                throw ProblemException.Forbidden(AuthErrors.NoActiveTenant, "Your account has no active organization.");
            case 1:
                return LoginResult.Session(await StartLoggedInSessionAsync(user, tenants[0].Id, request, ct));
            default:
                return LoginResult.Choose(tenants, tokens.CreatePreAuthToken(user));
        }
    }

    /// <summary>Second login step for users with several memberships (pre-auth token).</summary>
    public async Task<SessionTokens> SelectTenantAsync(Guid userId, int tokenVersion, Guid tenantId, RequestInfo request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || user.TokenVersion != tokenVersion || user.IsPlatformAdmin)
            throw ProblemException.Unauthorized(AuthErrors.TokenRevoked, "Please log in again.");

        await EnsureCanEnterTenantAsync(userId, tenantId, ct);
        return await StartLoggedInSessionAsync(user, tenantId, request, ct);
    }

    public async Task<SessionTokens> SwitchTenantAsync(Guid userId, Guid currentSessionId, Guid targetTenantId, RequestInfo request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId.ToString())
            ?? throw ProblemException.Unauthorized(AuthErrors.TokenRevoked, "Please log in again.");
        if (user.IsPlatformAdmin)
            throw ProblemException.Forbidden(AuthErrors.TenantNotAvailable, "Platform sessions cannot switch organization.");

        await EnsureCanEnterTenantAsync(userId, targetTenantId, ct);
        await sessions.RevokeAsync(currentSessionId, "tenant_switched", ct);
        var result = await sessions.StartAsync(user, targetTenantId, request, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.TenantSwitched, targetTenantId, userId, "AuthSession", result.SessionId), ct);
        return result;
    }

    public async Task LogoutAsync(Guid userId, Guid sessionId, Guid? tenantId, CancellationToken ct = default)
    {
        await sessions.RevokeAsync(sessionId, "logout", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.Logout, tenantId, userId, "AuthSession", sessionId), ct);
    }

    public async Task LogoutAllAsync(Guid userId, Guid? tenantId, CancellationToken ct = default)
    {
        await BumpTokenVersionAsync(userId, ct);
        await sessions.RevokeAllForUserAsync(userId, "logout_all", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.LogoutAll, tenantId, userId), ct);
    }

    public async Task<MeResult> GetMeAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw ProblemException.Unauthorized(AuthErrors.TokenRevoked, "Please log in again.");
        var session = await db.AuthSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct)
            ?? throw ProblemException.Unauthorized(AuthErrors.SessionRevoked, "Please log in again.");

        var me = new MeUser(user.Id, user.FullName, user.Email!);
        if (session.TenantId is not { } tenantId)
            return new MeResult(me, new MeSession("platform", null), [], [], false, [], [], [], []);

        var memberships = await ActiveTenantsAsync(userId, ct);
        var current = memberships.FirstOrDefault(m => m.Id == tenantId);
        var isOwner = await db.TenantMemberships.AnyAsync(m => m.TenantId == tenantId && m.UserId == userId && m.IsOwner, ct);
        var tenantName = current?.Name ?? await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Name).FirstAsync(ct);

        var granted = await permissions.GetAsync(tenantId, userId, ct);
        var reachesAll = granted.Contains(Permissions.Branches.ViewAll);
        var branches = await (
                from b in db.Branches.AsNoTracking()
                let link = db.UserBranches.FirstOrDefault(x => x.BranchId == b.Id && x.UserId == userId)
                where b.IsActive && (reachesAll || link != null)
                orderby b.IsHeadOffice descending, b.Name
                select new MeBranch(b.Id, b.Code, b.Name, b.IsHeadOffice, link != null && link.IsDefault, b.DefaultCashAccountId))
            .ToListAsync(ct);

        var layout = await MenuLayouts.ForUserAsync(db, userId, ct);
        bool CanOpen(string? p) => p is null || granted.Contains(p);
        return new MeResult(
            me,
            new MeSession("tenant", new MeTenant(tenantId, tenantName)),
            memberships.Select(m => new MeMembership(m.Id, m.Name)).ToList(),
            granted.Order().ToList(),
            isOwner,
            (await modules.EnabledAsync(tenantId, ct)).Order().ToList(),
            branches,
            MenuResolver.Resolve(layout, CanOpen),
            MenuResolver.HiddenPages(layout, CanOpen));
    }

    /// <summary>Bump → all access tokens (tv claim) and sessions of the user are invalid.</summary>
    public async Task BumpTokenVersionAsync(Guid userId, CancellationToken ct)
    {
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1), ct);
        authCache.InvalidateUser(userId);
    }

    /// <summary>Re-reads the (tracked) user after set-based updates such as a TokenVersion bump.</summary>
    internal async Task<AppUser> ReloadUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        await db.Entry(user).ReloadAsync(ct);
        return user;
    }

    internal async Task<SessionTokens> StartLoggedInSessionAsync(AppUser user, Guid? tenantId, RequestInfo request, CancellationToken ct)
    {
        await db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAt, clock.UtcNow), ct);
        var result = await sessions.StartAsync(user, tenantId, request, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.LoginSuccess, tenantId, user.Id, "AuthSession", result.SessionId), ct);
        return result;
    }

    private async Task EnsureCanEnterTenantAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        var tenants = await ActiveTenantsAsync(userId, ct);
        if (tenants.All(t => t.Id != tenantId))
            throw ProblemException.Forbidden(AuthErrors.TenantNotAvailable, "This organization is not available to you.");
    }

    /// <summary>Active memberships in Active tenants only (suspended tenants are never offered).</summary>
    private Task<List<TenantOption>> ActiveTenantsAsync(Guid userId, CancellationToken ct) =>
        (from m in db.TenantMemberships.AsNoTracking()
         join t in db.Tenants.AsNoTracking() on m.TenantId equals t.Id
         where m.UserId == userId && m.IsActive && t.Status == TenantStatus.Active
         orderby t.Name
         select new TenantOption(t.Id, t.Name))
        .ToListAsync(ct);
}
