using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Notifications;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Infrastructure.Notifications;

/// <summary>
/// A failed save goes into the user's own bell, already read (they saw the toast), so it can be looked up later:
/// "Could not save · Sales invoices" with the server's reason as the title.
/// </summary>
public sealed partial class FailureNotifier(IServiceScopeFactory scopes, IClock clock) : IFailureNotifier
{
    public async Task RecordAsync(Guid tenantId, Guid userId, string method, string path, int status, string problem, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, userId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var verb = method.ToUpperInvariant() switch { "DELETE" => "delete", "POST" => "save", _ => "save" };
        var area = Area(path);
        db.Notifications.Add(new Notification
        {
            Id = Uuid.New(), TenantId = tenantId, UserId = userId, Kind = NotificationKind.Error, Action = "request.failed",
            Title = NotificationFanout.Clip(string.IsNullOrWhiteSpace(problem) ? "Something went wrong." : problem, Notification.TitleMax)!,
            Body = NotificationFanout.Clip($"Could not {verb}{(area is null ? "" : " · " + area)}{(status >= 500 ? " (server error)" : "")}", Notification.BodyMax),
            ActorUserId = userId, CreatedAt = clock.UtcNow, ReadAt = clock.UtcNow,
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>"/api/sales/invoices/{id}/post" → "Sales · invoices · post".</summary>
    private static string? Area(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Where(p => !Guid.TryParse(p, out _) && !Digits().IsMatch(p)).Select(p => p.Replace('-', ' ')).ToList();
        if (parts.Count == 0) return null;
        parts[0] = char.ToUpperInvariant(parts[0][0]) + parts[0][1..];
        return string.Join(" · ", parts);
    }

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex Digits();
}
