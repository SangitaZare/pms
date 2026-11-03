using Pms.Domain.Enums;

namespace Pms.Application.Notifications;

/// <summary>Link is an in-app route such as "/leaves" that the bell opens when the item is clicked.</summary>
public record NotificationDto(int Id, NotificationType Type, string Title, string Message, string? Link, bool IsRead, DateTime CreatedAtUtc);

public record NotificationListQuery(bool UnreadOnly = false, int Page = 1, int PageSize = 20);

public record UnreadCountDto(int Count);

public record MarkedReadDto(int Marked);
