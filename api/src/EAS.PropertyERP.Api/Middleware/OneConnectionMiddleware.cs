using EAS.PropertyERP.Api.Live;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Api.Middleware;

/// <summary>
/// Opens the request's database connection once, after the tenant is known. EF Core otherwise opens and closes it
/// around every query, and each open runs the RLS session-context command first: two round trips per query.
/// The connection closes when the request's DbContext is disposed.
/// Not for /api/auth (login and company switch change the tenant mid-request) nor the live hub (a socket that stays
/// open would hold a pooled connection for hours).
/// </summary>
public sealed class OneConnectionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, AppDbContext db)
    {
        var path = context.Request.Path;
        if ((tenant.HasTenant || tenant.IsPlatform) && path.StartsWithSegments("/api")
            && !path.StartsWithSegments("/api/auth") && !path.StartsWithSegments(LiveHub.Path))
            await db.Database.OpenConnectionAsync(context.RequestAborted);
        await next(context);
    }
}
