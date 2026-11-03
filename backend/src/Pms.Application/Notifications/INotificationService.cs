using Pms.Application.Employees;

namespace Pms.Application.Notifications;

/// <summary>The signed-in person's own notifications. Nobody can read or change anyone else's.</summary>
public interface INotificationService
{
    /// <summary>Newest first. The bell dropdown asks for a small page; the Notifications screen pages through the history.</summary>
    Task<PagedResult<NotificationDto>> ListAsync(NotificationListQuery query, CancellationToken ct = default);

    /// <summary>The number on the bell. The app asks again every 60 seconds.</summary>
    Task<UnreadCountDto> GetUnreadCountAsync(CancellationToken ct = default);

    /// <summary>Marks one as read. Safe to repeat.</summary>
    Task<NotificationDto> MarkReadAsync(int id, CancellationToken ct = default);

    /// <summary>Marks everything unread as read and says how many changed.</summary>
    Task<MarkedReadDto> MarkAllReadAsync(CancellationToken ct = default);
}
