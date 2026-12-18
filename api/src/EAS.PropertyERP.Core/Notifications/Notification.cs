using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Notifications;

/// <summary>Info: someone else did something. Success: you did it. Warning: something was cancelled, removed or reversed. Error: it failed.</summary>
public enum NotificationKind { Info = 1, Success = 2, Warning = 3, Error = 4 }

/// <summary>
/// One line in a user's bell (notification centre): what happened, who did it, and where to look. Made from every
/// audited action (for everyone who may see that kind of record) and from every failed save (for the one who tried).
/// </summary>
public class Notification : ITenantOwned
{
    public const int TitleMax = 200;
    public const int BodyMax = 400;

    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>Who it is for.</summary>
    public Guid UserId { get; set; }
    public NotificationKind Kind { get; set; } = NotificationKind.Info;
    /// <summary>The audit action ("sale.posted"), or "request.failed".</summary>
    public string Action { get; set; } = default!;
    public string Title { get; set; } = default!;
    public string? Body { get; set; }
    /// <summary>The app route that shows the record, e.g. /app/sales/invoices/{id}.</summary>
    public string? Link { get; set; }
    public Guid? ActorUserId { get; set; }
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>Records a failed save (any 4xx/5xx answer to a change request) in the user's own notifications.</summary>
public interface IFailureNotifier
{
    Task RecordAsync(Guid tenantId, Guid userId, string method, string path, int status, string problem, CancellationToken ct = default);
}
