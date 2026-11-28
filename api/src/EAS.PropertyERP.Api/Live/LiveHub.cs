using EAS.PropertyERP.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace EAS.PropertyERP.Api.Live;

/// <summary>
/// Real-time hub at /api/hubs/live (ERP module 01 §3). Server → client only: the client has no hub methods to call
/// and can never choose a group. Groups come from the validated token:
/// a tenant session joins "tenant:{tid}" and "user:{uid}"; a platform session joins "platform" and "user:{uid}".
/// TenantResolutionMiddleware has already checked token version, session, membership and tenant status on the
/// negotiate/connect request; pre-auth tokens never get here.
/// </summary>
[Authorize]
public sealed class LiveHub(ILogger<LiveHub> logger) : Hub
{
    public const string Path = "/api/hubs/live";
    public const string ClientMethod = "live";
    public const string PlatformGroup = "platform";

    public static string TenantGroup(Guid tenantId) => $"tenant:{tenantId:D}";
    public static string UserGroup(Guid userId) => $"user:{userId:D}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        var isPreAuth = user?.FindFirst(AuthClaims.PreAuth)?.Value == "1";
        var isPlatform = user?.FindFirst(AuthClaims.Platform)?.Value == "1";
        Guid.TryParse(user?.FindFirst(AuthClaims.TenantId)?.Value, out var tenantId);
        Guid.TryParse(user?.FindFirst(AuthClaims.Subject)?.Value, out var userId);

        string? scopeGroup = isPreAuth || user?.FindFirst(AuthClaims.SessionId) is null || userId == Guid.Empty ? null
            : isPlatform ? PlatformGroup
            : tenantId != Guid.Empty ? TenantGroup(tenantId)
            : null;
        if (scopeGroup is null)
        {
            logger.LogWarning("Live hub connection without a tenant or platform session rejected");
            Context.Abort();   // fail closed: no session scope → no group, no events
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, scopeGroup, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}
