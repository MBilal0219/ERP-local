using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using Microsoft.AspNetCore.SignalR;

namespace EAS.PropertyERP.Api.Live;

/// <summary>Sends a LiveEvent to a tenant, user or platform group. Never throws: the write already committed.</summary>
public sealed class LiveNotifier(IHubContext<LiveHub> hub, IClock clock, ILogger<LiveNotifier> logger) : ILiveNotifier
{
    public Task PublishAsync(Guid tenantId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default) =>
        tenantId == Guid.Empty ? Task.CompletedTask : SendAsync(LiveHub.TenantGroup(tenantId), topic, ids);

    public Task PublishToUserAsync(Guid userId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default) =>
        userId == Guid.Empty ? Task.CompletedTask : SendAsync(LiveHub.UserGroup(userId), topic, ids);

    public Task PublishToPlatformAsync(string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default) =>
        SendAsync(LiveHub.PlatformGroup, topic, ids);

    private async Task SendAsync(string group, string topic, IReadOnlyList<Guid>? ids)
    {
        try
        {
            var evt = new LiveEvent(topic, ids ?? [], clock.UtcNow);
            await hub.Clients.Group(group).SendAsync(LiveHub.ClientMethod, evt, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live event {Topic} could not be published", topic);
        }
    }
}
