using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Notifications;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Notifications;

public sealed record NotificationItem(
    Guid Id, NotificationKind Kind, string Action, string Title, string? Body, string? Link,
    Guid? ActorUserId, string? ActorName, string? EntityType, Guid? EntityId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

/// <summary>Unread: lines not opened yet. Unseen: unread lines that came after the bell was last opened (the badge).</summary>
public sealed record NotificationPage(IReadOnlyList<NotificationItem> Items, int Total, int Page, int PageSize, int Unread, int Unseen, DateTimeOffset? SeenAt);

/// <summary>
/// The signed-in user's bell: only their own notifications in the current company. Reading never needs a permission;
/// what reached the bell was already limited to what they may see when it was made.
/// </summary>
public sealed class NotificationService(AppDbContext db, ITenantContext tenant, IClock clock)
{
    /// <summary>Older notifications are dropped when the list is read, so the table stays small.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(90);

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid UserId => tenant.UserId ?? throw new TenantContextMissingException();

    // Lines about one's own actions (written before 2026-12-30) stay out of the bell.
    private IQueryable<Notification> Mine => db.Notifications.Where(n => n.TenantId == TenantId && n.UserId == UserId && (n.ActorUserId == null || n.ActorUserId != UserId));

    public async Task<NotificationPage> ListAsync(bool unreadOnly, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        await PruneAsync(ct);
        var query = Mine.AsNoTracking();
        if (unreadOnly) query = query.Where(n => n.ReadAt == null);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var actorIds = rows.Where(r => r.ActorUserId != null).Select(r => r.ActorUserId!.Value).Distinct().ToList();
        var names = actorIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => actorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var items = rows.Select(n => new NotificationItem(n.Id, n.Kind, n.Action, n.Title, n.Body, n.Link, n.ActorUserId,
            n.ActorUserId is { } a && names.TryGetValue(a, out var name) ? name : null,
            n.EntityType, n.EntityId, n.CreatedAt, n.ReadAt)).ToList();
        var seenAt = await SeenAtAsync(ct);
        return new NotificationPage(items, total, page, pageSize, await UnreadCountAsync(ct), await UnseenCountAsync(seenAt, ct), seenAt);
    }

    public Task<int> UnreadCountAsync(CancellationToken ct = default) => Mine.CountAsync(n => n.ReadAt == null, ct);

    public async Task<int> UnseenCountAsync(CancellationToken ct = default) => await UnseenCountAsync(await SeenAtAsync(ct), ct);

    private Task<int> UnseenCountAsync(DateTimeOffset? seenAt, CancellationToken ct) =>
        Mine.CountAsync(n => n.ReadAt == null && (seenAt == null || n.CreatedAt > seenAt), ct);

    private IQueryable<TenantMembership> Membership => db.TenantMemberships.Where(m => m.TenantId == TenantId && m.UserId == UserId);

    private Task<DateTimeOffset?> SeenAtAsync(CancellationToken ct) => Membership.Select(m => m.BellSeenAt).FirstOrDefaultAsync(ct);

    /// <summary>The bell was opened: the badge clears; each line stays unread until it is opened or all are marked read.</summary>
    public async Task MarkSeenAsync(CancellationToken ct = default) =>
        await Membership.ExecuteUpdateAsync(s => s.SetProperty(m => m.BellSeenAt, clock.UtcNow), ct);

    public async Task MarkReadAsync(Guid id, CancellationToken ct = default)
    {
        var n = await Mine.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new ProblemException(404, "notification_not_found", "That notification was not found.");
        if (n.ReadAt is not null) return;
        n.ReadAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken ct = default)
    {
        var unread = await Mine.Where(n => n.ReadAt == null).ToListAsync(ct);
        foreach (var n in unread) n.ReadAt = clock.UtcNow;   // tracked updates, so open sessions hear notifications.changed
        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    private async Task PruneAsync(CancellationToken ct)
    {
        var cutoff = clock.UtcNow - KeepFor;
        await Mine.Where(n => n.CreatedAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
