using System.Threading.RateLimiting;
using EAS.PropertyERP.Api.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace EAS.PropertyERP.Api.Security;

/// <summary>
/// Per-IP fixed windows (M02 §7). "auth-strict" (default 10/min) guards credential endpoints;
/// "auth-session" (default 60/min) covers refresh/me/logout so several tabs behind one office IP still work.
/// Login is additionally limited per email in CredentialVerifier.
/// </summary>
public static class RateLimits
{
    public const string AuthStrict = "auth-strict";
    public const string AuthSession = "auth-session";

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var strict = config.GetValue("RateLimit:AuthStrictPerMinute", 10);
        var session = config.GetValue("RateLimit:AuthSessionPerMinute", 60);

        return services.AddRateLimiter(o =>
        {
            o.AddPolicy(AuthStrict, ctx => PerIp(ctx, strict));
            o.AddPolicy(AuthSession, ctx => PerIp(ctx, session));
            o.OnRejected = (ctx, _) => new ValueTask(Problems.WriteAsync(ctx.HttpContext, 429, "rate_limited", "Too many requests. Try again in a minute."));
        });
    }

    private static RateLimitPartition<string> PerIp(HttpContext ctx, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
