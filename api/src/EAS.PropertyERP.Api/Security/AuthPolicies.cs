using EAS.PropertyERP.Core.Security;
using Microsoft.AspNetCore.Authorization;

namespace EAS.PropertyERP.Api.Security;

public static class AuthPolicies
{
    /// <summary>Only the pre-auth (tenant selection) token.</summary>
    public const string PreAuth = "PreAuth";
    /// <summary>Only the forced password change token (M02 §6.7a).</summary>
    public const string PasswordChange = "PasswordChange";
    /// <summary>EAS super admin session (plt=1). Used by /api/platform/* (M01).</summary>
    public const string PlatformAdmin = "PlatformAdmin";

    /// <summary>Default and fallback: an authenticated session token (has "sid"). Pre-auth tokens never pass.</summary>
    public static AuthorizationPolicy Session { get; } = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireClaim(AuthClaims.SessionId)
        .Build();

    public static void Configure(AuthorizationOptions options)
    {
        options.DefaultPolicy = Session;
        options.FallbackPolicy = Session;   // default deny: every endpoint needs a session unless [AllowAnonymous]
        options.AddPolicy(PreAuth, p => p.RequireAuthenticatedUser().RequireClaim(AuthClaims.PreAuth, "1"));
        options.AddPolicy(PasswordChange, p => p.RequireAuthenticatedUser().RequireClaim(AuthClaims.PasswordChange, "1"));
        options.AddPolicy(PlatformAdmin, p => p.Combine(Session).RequireClaim(AuthClaims.Platform, "1"));
    }
}
