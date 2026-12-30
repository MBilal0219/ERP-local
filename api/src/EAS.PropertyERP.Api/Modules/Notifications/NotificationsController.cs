using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Modules.Notifications;
using EAS.PropertyERP.Modules.Stock.Reports;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Notifications;

/// <summary>The signed-in user's bell (notification centre). Everyone in a company has one; it only shows their own.</summary>
[ApiController]
[Route("api/notifications")]
public sealed class NotificationsController(NotificationService notifications, ExpiryAlertService expiry, ILogger<NotificationsController> log) : ControllerBase
{
    [HttpGet]
    [AllowAnyTenantUser]
    public async Task<NotificationPage> List([FromQuery] bool unread = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        await DailyAlertsAsync(ct);
        return await notifications.ListAsync(unread, page, pageSize, ct);
    }

    [HttpGet("unread-count")]
    [AllowAnyTenantUser]
    public async Task<object> UnreadCount(CancellationToken ct)
    {
        await DailyAlertsAsync(ct);
        return new { count = await notifications.UnreadCountAsync(ct), unseen = await notifications.UnseenCountAsync(ct) };
    }

    [HttpPost("seen")]
    [AllowAnyTenantUser]
    public async Task<IActionResult> Seen(CancellationToken ct)
    {
        await notifications.MarkSeenAsync(ct);
        return NoContent();
    }

    /// <summary>Time-based alerts (batch expiry) are made when the bell loads; a failure there never breaks the bell.</summary>
    private async Task DailyAlertsAsync(CancellationToken ct)
    {
        try
        {
            await expiry.EnsureTodayAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Batch expiry alert skipped");
        }
    }

    [HttpPost("{id:guid}/read")]
    [AllowAnyTenantUser]
    public async Task<IActionResult> Read(Guid id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    [AllowAnyTenantUser]
    public async Task<object> ReadAll(CancellationToken ct) => new { count = await notifications.MarkAllReadAsync(ct) };
}
