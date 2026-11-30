using System.Text;

namespace EAS.PropertyERP.Infrastructure.Identity;

/// <summary>Bound from "Jwt". SigningKey comes from user-secrets (dev) or server-only config (prod) — never from the repo.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Jwt";
    public const int MinSigningKeyBytes = 32;

    public string Issuer { get; set; } = "EAS.PropertyERP";
    public string Audience { get; set; } = "EAS.PropertyERP.Web";
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int PreAuthTokenMinutes { get; set; } = 5;
    public int PasswordChangeTokenMinutes { get; set; } = 10;
    public int RefreshTokenDays { get; set; } = 14;
    public int SessionAbsoluteDays { get; set; } = 30;
    /// <summary>Reuse of a token rotated within this window = multi-tab race, not theft (decision Q4).</summary>
    public int RefreshRaceGraceSeconds { get; set; } = 10;
    public int InviteLifetimeHours { get; set; } = 72;
    /// <summary>Per-email login attempts per minute (per-IP limit is the rate limiter).</summary>
    public int LoginAttemptsPerEmailPerMinute { get; set; } = 10;

    public bool HasValidSigningKey() =>
        !string.IsNullOrWhiteSpace(SigningKey) && Encoding.UTF8.GetByteCount(SigningKey) >= MinSigningKeyBytes;
}

/// <summary>Bound from "App". PublicBaseUrl = the site origin used in email links and the refresh Origin check.</summary>
public sealed class AppOptions
{
    public const string SectionName = "App";
    public string PublicBaseUrl { get; set; } = "http://localhost:4200";
}

/// <summary>Bound from ConnectionStrings:Default.</summary>
public sealed class DatabaseOptions
{
    public string ConnectionString { get; set; } = string.Empty;
}
