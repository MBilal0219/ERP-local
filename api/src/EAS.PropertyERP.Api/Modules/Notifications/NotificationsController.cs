using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Modules.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Notifications;

/// <summary>The signed-in user's bell (notification centre). Everyone in a company has one; it only shows their own.</summary>
[ApiController]
[Route("api/notifications")]
public sealed class NotificationsController(NotificationService notifications) : ControllerBase
{
    [HttpGet]
    [AllowAnyTenantUser]
    public Task<NotificationPage> List([FromQuery] bool unread = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) => notifications.ListAsync(unread, page, pageSize, ct);

    [HttpGet("unread-count")]
    [AllowAnyTenantUser]
    public async Task<object> UnreadCount(CancellationToken ct) => new { count = await notifications.UnreadCountAsync(ct) };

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
