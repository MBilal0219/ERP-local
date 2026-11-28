using EAS.PropertyERP.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace EAS.PropertyERP.Api.Live;

/// <summary>
/// Real-time hub at /api/hubs/live (ERP module 01 §3). Server → client only: the client has no hub methods to call
/// and can never choose a group. On connect the connection joins "tenant:{tid}", with tid read from the validated
/// token. TenantResolutionMiddleware has already checked token version, session, membership and tenant status on the
/// negotiate/connect request, and rejects platform tokens on this path.
/// </summary>
[Authorize]
public sealed class LiveHub(ILogger<LiveHub> logger) : Hub
{
    public const string Path = "/api/hubs/live";
    public const string ClientMethod = "live";

    public static string TenantGroup(Guid tenantId) => $"tenant:{tenantId:D}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        var tid = user?.FindFirst(AuthClaims.TenantId)?.Value;
        var isTenantSession = user?.FindFirst(AuthClaims.Platform)?.Value != "1" && user?.FindFirst(AuthClaims.PreAuth)?.Value != "1";
        if (!isTenantSession || !Guid.TryParse(tid, out var tenantId) || user?.FindFirst(AuthClaims.SessionId) is null)
        {
            logger.LogWarning("Live hub connection without a tenant session rejected");
            Context.Abort();   // fail closed: no tenant → no group, no events
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, TenantGroup(tenantId), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}
