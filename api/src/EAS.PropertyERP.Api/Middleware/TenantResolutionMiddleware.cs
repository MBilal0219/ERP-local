using EAS.PropertyERP.Api.Http;
using EAS.PropertyERP.Api.Live;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;

namespace EAS.PropertyERP.Api.Middleware;

/// <summary>
/// Runs after UseAuthentication, before UseAuthorization (M01 §4.2, M02 §5).
/// Validates the token against live state (TokenVersion, session, membership, tenant status)
/// and sets ITenantContext. TenantId comes ONLY from the validated "tid" claim.
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ICurrentUser current, AuthStateCache cache, ITenantContextSetter tenant)
    {
        if (!current.IsAuthenticated || current.UserId is not { } userId)
        {
            await next(context);   // anonymous: context stays empty → tenant data fails closed
            return;
        }

        var ct = context.RequestAborted;
        var path = context.Request.Path;
        var isPlatformPath = path.StartsWithSegments("/api/platform");
        var isAuthPath = path.StartsWithSegments("/api/auth");
        var isHubPath = path.StartsWithSegments(LiveHub.Path);   // both session kinds; the hub picks the group from the token

        var user = await cache.GetUserAsync(userId, ct);
        if (user is null || !user.IsActive || current.TokenVersion != user.TokenVersion)
        {
            await Problems.WriteAsync(context, 401, AuthErrors.TokenRevoked, "Your session has ended. Please log in again.");
            return;
        }

        if (current.IsPreAuth)
        {
            if (!path.StartsWithSegments("/api/auth/select-tenant"))
            {
                await Problems.WriteAsync(context, 401, AuthErrors.PreAuthRequired, "Choose an organization first.");
                return;
            }
            await next(context);
            return;
        }

        if (current.IsPasswordChange)
        {
            if (!path.StartsWithSegments("/api/auth/password/first-change"))
            {
                await Problems.WriteAsync(context, 401, AuthErrors.PasswordChangeRequired, "Choose your own password first.");
                return;
            }
            await next(context);
            return;
        }

        if (current.SessionId is not { } sessionId || !await cache.IsSessionActiveAsync(sessionId, ct))
        {
            await Problems.WriteAsync(context, 401, AuthErrors.SessionRevoked, "Your session has ended. Please log in again.");
            return;
        }

        if (current.IsPlatform)
        {
            if (!user.IsPlatformAdmin)
            {
                await Problems.WriteAsync(context, 401, AuthErrors.TokenRevoked, "Your session has ended. Please log in again.");
                return;
            }
            if (!isPlatformPath && !isAuthPath && !isHubPath)
            {
                await Problems.WriteAsync(context, 403, "platform_token_not_allowed", "Platform sessions cannot access organization data.");
                return;
            }
            tenant.SetPlatform(userId);
        }
        else if (current.TenantId is { } tenantId)
        {
            if (isPlatformPath)
            {
                await Problems.WriteAsync(context, 403, "tenant_token_not_allowed", "This area is for EAS platform administrators.");
                return;
            }

            var membership = await cache.GetMembershipAsync(tenantId, userId, ct);
            if (membership is null || !membership.IsActive)
            {
                await Problems.WriteAsync(context, 403, AuthErrors.MembershipInactive, "Your access to this organization is no longer active.");
                return;
            }
            if (membership.TenantStatus != TenantStatus.Active)
            {
                await Problems.WriteAsync(context, 403, AuthErrors.TenantSuspended, "This organization is currently suspended.");
                return;
            }
            tenant.SetTenant(tenantId, userId);
        }
        else
        {
            await Problems.WriteAsync(context, 401, "token_invalid", "Please log in again.");
            return;
        }

        await next(context);
    }
}
