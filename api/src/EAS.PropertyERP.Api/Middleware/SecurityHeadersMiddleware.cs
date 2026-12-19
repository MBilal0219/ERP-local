namespace EAS.PropertyERP.Api.Middleware;

/// <summary>
/// Security headers. Two CSPs: a locked-down one for /api (JSON only) and a same-origin one for the
/// Angular SPA served from wwwroot (no inline scripts — the theme no-flash script is a static file).
/// The SPA may compile WebAssembly ('wasm-unsafe-eval', not JS eval): the barcode reader (zxing-wasm, served from /vendor).
/// Frames: same-origin pages and blob: URLs the SPA itself makes (the document designer's PDF preview).
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string ApiCsp = "default-src 'none'; frame-ancestors 'none'";

    private const string SpaCsp =
        "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "font-src 'self' data:; connect-src 'self'; frame-src 'self' blob:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    // Hangfire dashboard renders inline scripts/styles; it is behind the platform-admin dashboard cookie.
    private const string JobsCsp =
        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        var isApi = context.Request.Path.StartsWithSegments("/api");

        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";   // reset/invite links carry tokens in the URL
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        headers.ContentSecurityPolicy = isApi ? ApiCsp : context.Request.Path.StartsWithSegments("/jobs") ? JobsCsp : SpaCsp;

        if (context.Request.Path.StartsWithSegments("/api/auth"))
            headers.CacheControl = "no-store";

        return next(context);
    }
}
