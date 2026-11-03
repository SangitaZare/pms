using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Application.Notifications;
using Pms.Domain.Entities;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Notifications;

public class NotificationService(PmsDbContext db, ICurrentUser caller) : INotificationService
{
    public async Task<PagedResult<NotificationDto>> ListAsync(NotificationListQuery query, CancellationToken ct = default)
    {
        var mine = Mine();
        if (query.UnreadOnly)
            mine = mine.Where(n => !n.IsRead);

        var total = await mine.CountAsync(ct);
        var page = await mine.OrderByDescending(n => n.CreatedAtUtc).ThenByDescending(n => n.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);

        return new PagedResult<NotificationDto>(page.Select(ToDto).ToList(), total, query.Page, query.PageSize);
    }

    public async Task<UnreadCountDto> GetUnreadCountAsync(CancellationToken ct = default) =>
        new(await Mine().CountAsync(n => !n.IsRead, ct));

    public async Task<NotificationDto> MarkReadAsync(int id, CancellationToken ct = default)
    {
        // Someone else's notification looks exactly like one that does not exist.
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientEmployeeId == caller.EmployeeId, ct)
            ?? throw new NotFoundException("Notification not found.");

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await db.SaveChangesAsync(ct);
        }

        return ToDto(notification);
    }

    public async Task<MarkedReadDto> MarkAllReadAsync(CancellationToken ct = default)
    {
        var unread = await db.Notifications.Where(n => n.RecipientEmployeeId == caller.EmployeeId && !n.IsRead).ToListAsync(ct);
        foreach (var notification in unread)
            notification.IsRead = true;

        await db.SaveChangesAsync(ct);
        return new MarkedReadDto(unread.Count);
    }

    /// <summary>Every query starts here, so a notification belonging to someone else can never be returned or counted.</summary>
    private IQueryable<Notification> Mine()
    {
        var me = caller.EmployeeId;
        return db.Notifications.AsNoTracking().Where(n => n.RecipientEmployeeId == me);
    }

    private static NotificationDto ToDto(Notification n) => new(n.Id, n.Type, n.Title, n.Message, n.Link, n.IsRead, n.CreatedAtUtc);
}
