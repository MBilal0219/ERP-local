using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Notifications;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Infrastructure.Notifications;

/// <summary>
/// Every audited action becomes a notification (added to the audit's own unit of work):
/// - for every other active member who may see that kind of record (its View permission), unread; day-to-day work
///   (bills, stock, vouchers, items) only when it is deleted, cancelled or reversed;
/// - for a user the action is about (their roles, access, branches), unread, whatever their permissions.
/// The one who did it gets nothing: the page already toasted it, and the audit log keeps the history.
/// </summary>
internal static class NotificationFanout
{
    public static async Task AddAsync(IServiceProvider services, AppDbContext db, Guid tenantId, AuditEntry entry, string? changesJson,
        DateTimeOffset now, CancellationToken ct)
    {
        if (NotificationCatalog.IsSkipped(entry.Action)) return;
        Guid? actorId = entry.UserId is { } u && u != Guid.Empty ? u : null;
        var actor = actorId is null ? null : await db.Users.AsNoTracking().Where(x => x.Id == actorId).Select(x => x.FullName).FirstOrDefaultAsync(ct);
        actor ??= "Someone";
        var text = NotificationCatalog.Describe(entry.Action, entry.EntityType, entry.EntityId, changesJson, actor);
        var members = await db.TenantMemberships.AsNoTracking().Where(m => m.TenantId == tenantId && m.IsActive).Select(m => m.UserId).Distinct().ToListAsync(ct);
        var permissions = services.GetRequiredService<IPermissionService>();

        foreach (var userId in members)
        {
            if (userId == actorId) continue;
            var isSubject = entry.EntityType == "User" && entry.EntityId == userId;
            if (!isSubject && (text.Permission is null || !await permissions.HasAsync(tenantId, userId, text.Permission, ct))) continue;
            db.Notifications.Add(new Notification
            {
                Id = Uuid.New(), TenantId = tenantId, UserId = userId, Action = Clip(entry.Action, 80)!,
                Kind = text.KindForOthers, Title = text.Title,
                Body = Clip(text.Body, Notification.BodyMax), Link = text.Link, ActorUserId = actorId, EntityType = Clip(entry.EntityType, 60),
                EntityId = entry.EntityId, CreatedAt = now,
            });
        }
    }

    internal static string? Clip(string? text, int max) => text is null || text.Length <= max ? text : text[..(max - 1)] + "…";
}
