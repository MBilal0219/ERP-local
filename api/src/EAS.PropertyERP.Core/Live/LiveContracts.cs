namespace EAS.PropertyERP.Core.Live;

/// <summary>
/// Real-time change notifications (ERP module 01 §3). Call ONLY after the database write committed
/// (SaveChanges / transaction commit succeeded). Payloads carry ids and topics only — never data the receiver
/// could not read through the API; clients re-fetch. Publishing never throws: a lost event only delays a refresh.
/// </summary>
public interface ILiveNotifier
{
    Task PublishAsync(Guid tenantId, string topic, IReadOnlyList<Guid>? ids = null, CancellationToken ct = default);
}

/// <summary>Topic names. "*.changed" = re-fetch whatever shows this kind of data.</summary>
public static class LiveTopics
{
    public const string UsersChanged = "users.changed";
    public const string RolesChanged = "roles.changed";
    public const string PlazasChanged = "plazas.changed";
    public const string DashboardChanged = "dashboard.changed";
}

/// <summary>What a client receives (hub method "live").</summary>
public sealed record LiveEvent(string Topic, IReadOnlyList<Guid> Ids, DateTimeOffset At);

/// <summary>Publishes a module topic and then dashboard.changed (the dashboard shows counts of every module).</summary>
public static class LiveNotifierExtensions
{
    public static async Task PublishWithDashboardAsync(this ILiveNotifier live, Guid tenantId, string topic, Guid? id = null, CancellationToken ct = default)
    {
        IReadOnlyList<Guid> ids = id is { } value ? [value] : [];
        await live.PublishAsync(tenantId, topic, ids, ct);
        await live.PublishAsync(tenantId, LiveTopics.DashboardChanged, null, ct);
    }
}
