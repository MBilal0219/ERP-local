using EAS.PropertyERP.Infrastructure.Identity;
using Hangfire.Dashboard;
using Microsoft.AspNetCore.DataProtection;

namespace EAS.PropertyERP.Api.Security;

/// <summary>
/// The Hangfire dashboard (/jobs) is opened by a browser navigation, which cannot carry the in-memory Bearer token.
/// A platform admin first calls POST /api/platform/jobs-session (Bearer, PlatformAdmin policy); that sets a
/// short-lived (30 min), Data-Protection-encrypted, httpOnly SameSite=Strict cookie scoped to /jobs.
/// Every dashboard request re-checks that the user is still an active platform admin with the same TokenVersion.
/// </summary>
public static class JobsDashboardCookie
{
    public const string Name = "eas_jobs";
    public const string Path = "/jobs";
    private const string Purpose = "EAS.JobsDashboard.v1";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    public static void Issue(HttpContext http, Guid userId, int tokenVersion)
    {
        var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).ToTimeLimitedDataProtector();
        var value = protector.Protect($"{userId:N}:{tokenVersion}", Lifetime);
        http.Response.Cookies.Append(Name, value, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = Path,
            Expires = DateTimeOffset.UtcNow.Add(Lifetime), IsEssential = true,
        });
    }

    public static (Guid UserId, int TokenVersion)? Read(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(Name, out var value) || string.IsNullOrEmpty(value)) return null;
        try
        {
            var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).ToTimeLimitedDataProtector();
            var parts = protector.Unprotect(value).Split(':');
            return (Guid.ParseExact(parts[0], "N"), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException or IndexOutOfRangeException)
        {
            return null;   // expired or tampered
        }
    }
}

public sealed class PlatformJobsDashboardFilter : IDashboardAsyncAuthorizationFilter
{
    public async Task<bool> AuthorizeAsync(DashboardContext context)
    {
        var http = context.GetHttpContext();
        if (JobsDashboardCookie.Read(http) is not { } ticket) return false;
        var state = await http.RequestServices.GetRequiredService<AuthStateCache>().GetUserAsync(ticket.UserId, http.RequestAborted);
        return state is { IsActive: true, IsPlatformAdmin: true } && state.TokenVersion == ticket.TokenVersion;
    }
}
