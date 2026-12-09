using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Api.Security;

/// <summary>
/// The refresh token lives ONLY here: httpOnly, Secure, SameSite=Strict, Path=/api/auth (M02 §5, Q1).
/// The access token is never put in a cookie.
/// Development over plain http (opening the dev server by its LAN IP from another computer) drops Secure, because
/// browsers keep Secure cookies only on https and localhost; every other case stays Secure.
/// </summary>
public static class AuthCookies
{
    public const string RefreshCookie = "eas_rt";
    public const string CookiePath = "/api/auth";

    public static void SetRefresh(HttpResponse response, SessionTokens tokens) =>
        response.Cookies.Append(RefreshCookie, tokens.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Secure(response.HttpContext.Request),
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = tokens.RefreshTokenExpiresAt,
            IsEssential = true,
        });

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(RefreshCookie, new CookieOptions
        {
            HttpOnly = true, Secure = Secure(response.HttpContext.Request), SameSite = SameSiteMode.Strict, Path = CookiePath,
        });

    private static bool Secure(HttpRequest request) =>
        request.IsHttps || !request.HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment();

    /// <summary>
    /// Cookie-authenticated endpoints: reject when an Origin header is present and is neither the
    /// configured site origin (App:PublicBaseUrl) nor this request's own origin.
    /// </summary>
    public static void EnsureSameOrigin(HttpRequest request, IOptions<AppOptions> app)
    {
        var origin = request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin)) return;

        var own = $"{request.Scheme}://{request.Host}";
        var site = Uri.TryCreate(app.Value.PublicBaseUrl, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : null;
        if (string.Equals(origin, own, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(origin, site, StringComparison.OrdinalIgnoreCase)) return;

        throw ProblemException.Forbidden(AuthErrors.OriginRejected, "Request origin not allowed.");
    }
}
