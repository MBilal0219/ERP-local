using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Notifications;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Stock.Reports;

/// <summary>
/// The near-expiry line in the bell: once a business day, the first time a stock user's bell loads, one notification
/// counts their expired and near-expiry batches (Inventory control's days) and links to Batch expiry. Nothing when batch
/// expiry is off, the Stock module is off, the user cannot see stock, or no batch is near.
/// shortcut: made when the bell loads, not by a timer; a scheduled job is the upgrade if alerts must arrive unopened.
/// </summary>
public sealed class ExpiryAlertService(
    AppDbContext db, ITenantContext tenant, ITenantModules modules, IPermissionService permissions, StockReportService reports, IClock clock)
{
    public const string Action = "stock.expiry-alert";

    public Task EnsureTodayAsync(CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (tenant.TenantId is not { } tenantId || tenant.UserId is not { } userId) return;
        var now = clock.UtcNow;
        var today = BusinessDate.Of(now);
        var dayStart = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(5));
        // One check per user per day, also when two bell requests arrive together.
        await AccountsLock.AcquireAsync(db, tenantId, $"expiry-alert:{userId:N}", ct);
        if (await db.Notifications.AnyAsync(n => n.UserId == userId && n.Action == Action && n.CreatedAt >= dayStart, ct)) return;

        var settings = await db.InventorySettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (settings is { BatchExpiryEnabled: false }
            || !await modules.IsEnabledAsync(tenantId, ErpModules.Stock, ct)
            || !await permissions.HasAsync(tenantId, userId, Permissions.Stock.View, ct)) return;

        var rows = await reports.ExpiryAsync(null, settings?.NearExpiryDays ?? 30, ct);
        var expired = rows.Count(r => r.Status == "Expired");
        var near = rows.Count(r => r.Status == "Near");
        if (expired + near == 0) return;

        var parts = new List<string>();
        if (expired > 0) parts.Add($"{expired} expired");
        if (near > 0) parts.Add($"{near} expiring within {settings?.NearExpiryDays ?? 30} days");
        db.Notifications.Add(new Notification
        {
            Id = Uuid.New(), TenantId = tenantId, UserId = userId, Action = Action, Kind = NotificationKind.Warning,
            Title = $"Batch expiry: {string.Join(", ", parts)}",
            Body = Clip(string.Join(", ", rows.Take(3).Select(r => $"{r.ProductName} ({r.BatchNo})")) + (rows.Count > 3 ? $" and {rows.Count - 3} more" : "")),
            Link = "/app/stock/expiry", EntityType = "StockBatch", CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
    }, ct);

    private static string Clip(string text) => text.Length <= Notification.BodyMax ? text : text[..(Notification.BodyMax - 1)] + "…";
}
