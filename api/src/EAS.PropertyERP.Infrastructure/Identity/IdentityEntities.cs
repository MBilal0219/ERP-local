using Microsoft.AspNetCore.Identity;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>A login. Identity is used for users/passwords only — never IdentityRole (M02 §4).</summary>
public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = default!;
    public bool IsPlatformAdmin { get; set; }
    /// <summary>Bump → every access token and session of the user becomes invalid.</summary>
    public int TokenVersion { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>An administrator typed the password: the user must choose their own before any session starts (M02 §6.7a).</summary>
    public bool MustChangePassword { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
}

/// <summary>
/// One login on one device for one tenant (or the platform). Its Id is the refresh-token
/// family id and the JWT "sid" claim (decision Q2). Global table.
/// </summary>
public class AuthSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? TenantId { get; set; }
    /// <summary>User.TokenVersion at session start; a mismatch on refresh means revoked.</summary>
    public int TokenVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }
    public string? CreatedByIp { get; set; }
    public string? UserAgent { get; set; }
    public string? DeviceType { get; set; }
    public string? Platform { get; set; }
    public string? Browser { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}

/// <summary>Only the SHA-256 hash of the raw refresh token is stored. Global table.</summary>
public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid AuthSessionId { get; set; }
    public AuthSession AuthSession { get; set; } = default!;
    public string TokenHash { get; set; } = default!;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
    public DateTimeOffset? ReuseDetectedAt { get; set; }
}

/// <summary>Invitation to join a tenant. Only the token hash is stored. Global table.</summary>
public class UserInvite
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = default!;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid InvitedByUserId { get; set; }

    public bool IsValid(DateTimeOffset now) => AcceptedAt is null && RevokedAt is null && ExpiresAt > now;
}
