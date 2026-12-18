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
/// - for every active member who may see that kind of record (its View permission), unread;
/// - for a user the action is about (their roles, access, branches), unread, whatever their permissions;
/// - for the one who did it, already read ("You posted sale …"), so their bell keeps a history without a badge.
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
            var isActor = userId == actorId;
            var isSubject = entry.EntityType == "User" && entry.EntityId == userId;
            if (!isActor && !isSubject && (text.Permission is null || !await permissions.HasAsync(tenantId, userId, text.Permission, ct))) continue;
            db.Notifications.Add(new Notification
            {
                Id = Uuid.New(), TenantId = tenantId, UserId = userId, Action = Clip(entry.Action, 80)!,
                Kind = isActor ? (text.KindForOthers == NotificationKind.Warning ? NotificationKind.Warning : NotificationKind.Success) : text.KindForOthers,
                Title = isActor && text.Title.StartsWith(actor + " ", StringComparison.Ordinal) ? "You" + text.Title[actor.Length..] : text.Title,
                Body = Clip(text.Body, Notification.BodyMax), Link = text.Link, ActorUserId = actorId, EntityType = Clip(entry.EntityType, 60),
                EntityId = entry.EntityId, CreatedAt = now, ReadAt = isActor ? now : null,
            });
        }
    }

    internal static string? Clip(string? text, int max) => text is null || text.Length <= max ? text : text[..(max - 1)] + "…";
}
