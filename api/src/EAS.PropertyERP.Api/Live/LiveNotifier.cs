using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using Microsoft.AspNetCore.SignalR;

namespace EAS.PropertyERP.Api.Live;

/// <summary>Sends a LiveEvent to the tenant's group. Never throws: the write already committed.</summary>
public sealed class LiveNotifier(IHubContext<LiveHub> hub, IClock clock, ILogger<LiveNotifier> logger) : ILiveNotifier
{
    public async Task PublishAsync(Guid tenantId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty) return;
        try
        {
            var evt = new LiveEvent(topic, ids ?? [], clock.UtcNow);
            await hub.Clients.Group(LiveHub.TenantGroup(tenantId)).SendAsync(LiveHub.ClientMethod, evt, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live event {Topic} could not be published", topic);
        }
    }
}
