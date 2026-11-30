namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>Caller network info for session records and audit.</summary>
public sealed record RequestInfo(string? Ip, string? UserAgent);

/// <summary>An issued access token + the raw refresh token (goes only into the httpOnly cookie).</summary>
public sealed record SessionTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    Guid SessionId);

public sealed record TenantOption(Guid Id, string Name);

/// <summary>Either tokens (0/1 tenant or platform) or a tenant choice with a pre-auth token.</summary>
public sealed record LoginResult(SessionTokens? Tokens, IReadOnlyList<TenantOption>? Tenants, IssuedToken? PreAuth)
{
    public bool RequiresTenantSelection => Tokens is null;
    public static LoginResult Session(SessionTokens tokens) => new(tokens, null, null);
    public static LoginResult Choose(IReadOnlyList<TenantOption> tenants, IssuedToken preAuth) => new(null, tenants, preAuth);
}

public sealed record MeUser(Guid Id, string FullName, string Email);
public sealed record MeTenant(Guid Id, string Name);
public sealed record MeSession(string Type, MeTenant? Tenant);
public sealed record MeMembership(Guid TenantId, string Name);
public sealed record MeBranch(Guid Id, string Code, string Name, bool IsHeadOffice, bool IsDefault);

/// <summary>GET /api/auth/me (M02 §6.8). Permissions stay empty until M03.</summary>
public sealed record MeResult(
    MeUser User,
    MeSession Session,
    IReadOnlyList<MeMembership> Memberships,
    IReadOnlyList<string> Permissions,
    bool IsOwner,
    /// <summary>Codes of the modules switched on for the organization.</summary>
    IReadOnlyList<string> Modules,
    /// <summary>Active branches this user may work in.</summary>
    IReadOnlyList<MeBranch> Branches);

public sealed record InviteInfo(string Email, string TenantName, bool ExistingUser);

/// <summary>Only returned to trusted callers (seeders, provisioning, tests) — never over HTTP.</summary>
public sealed record CreatedInvite(Guid InviteId, Guid UserId, string RawToken, string Email, string TenantName);

public static class AuthErrors
{
    public const string InvalidCredentials = "invalid_credentials";
    public const string TooManyAttempts = "too_many_attempts";
    public const string NoActiveTenant = "no_active_tenant";
    public const string TenantNotAvailable = "tenant_not_available";
    public const string PreAuthRequired = "pre_auth_required";
    public const string RefreshMissing = "refresh_missing";
    public const string RefreshInvalid = "refresh_invalid";
    public const string RefreshRace = "refresh_race";
    public const string TokenReused = "token_reused";
    public const string TokenRevoked = "token_revoked";
    public const string SessionRevoked = "session_revoked";
    public const string SessionNotFound = "session_not_found";
    public const string MembershipInactive = "membership_inactive";
    public const string TenantSuspended = "tenant_suspended";
    public const string InviteInvalid = "invite_invalid";
    public const string InviteRequiresLogin = "invite_requires_login";
    public const string InviteNewUserOnly = "invite_new_user_only";
    public const string InvalidReset = "invalid_reset";
    public const string PasswordInvalid = "password_invalid";
    public const string CurrentPasswordInvalid = "current_password_invalid";
    public const string OriginRejected = "origin_rejected";
    public const string PlatformAdminNoMembership = "platform_admin_no_membership";
    public const string AlreadyMember = "already_member";
}
