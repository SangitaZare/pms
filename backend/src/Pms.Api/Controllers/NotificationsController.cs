using Microsoft.AspNetCore.Mvc;
using Pms.Application.Employees;
using Pms.Application.Notifications;

namespace Pms.Api.Controllers;

/// <summary>Everyone signed in has a bell, Admin included.</summary>
[ApiController]
[Route("api/notifications")]
public class NotificationsController(INotificationService notifications) : ControllerBase
{
    /// <summary>Own notifications, newest first, paged. Use unreadOnly=true for just the unread ones.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationDto>>> List([FromQuery] NotificationListQuery query, CancellationToken ct) =>
        await notifications.ListAsync(query, ct);

    /// <summary>The number on the bell.</summary>
    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountDto>> UnreadCount(CancellationToken ct) =>
        await notifications.GetUnreadCountAsync(ct);

    /// <summary>Mark one as read.</summary>
    [HttpPost("{id:int}/read")]
    public async Task<ActionResult<NotificationDto>> MarkRead(int id, CancellationToken ct) =>
        await notifications.MarkReadAsync(id, ct);

    /// <summary>Mark everything as read.</summary>
    [HttpPost("read-all")]
    public async Task<ActionResult<MarkedReadDto>> MarkAllRead(CancellationToken ct) =>
        await notifications.MarkAllReadAsync(ct);
}
