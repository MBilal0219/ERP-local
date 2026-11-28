using EAS.PropertyERP.Core.Live;

namespace EAS.PropertyERP.Infrastructure.Persistence.Interceptors;

/// <summary>Used by hosts without the live hub (e.g. command-line tools): live events go nowhere.</summary>
public sealed class NullLiveNotifier : ILiveNotifier
{
    public Task PublishAsync(Guid tenantId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default) => Task.CompletedTask;
    public Task PublishToUserAsync(Guid userId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default) => Task.CompletedTask;
    public Task PublishToPlatformAsync(string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default) => Task.CompletedTask;
}
