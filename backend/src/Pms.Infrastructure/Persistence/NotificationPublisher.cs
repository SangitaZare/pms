using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;

namespace Pms.Infrastructure.Persistence;

public class NotificationPublisher(PmsDbContext db) : INotificationPublisher
{
    public void Add(int recipientEmployeeId, NotificationType type, string title, string message, string? link = null) =>
        db.Notifications.Add(new Notification
        {
            RecipientEmployeeId = recipientEmployeeId,
            Type = type,
            Title = title,
            Message = message,
            Link = link
        });

    public async Task AddForHrAsync(NotificationType type, string title, string message, string? link = null, int? exceptEmployeeId = null, CancellationToken ct = default)
    {
        var recipients = await (
            from e in db.Employees.AsNoTracking()
            join ur in db.UserRoles on e.UserId equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            where e.IsActive && r.Name == Roles.HR && e.Id != exceptEmployeeId
            select e.Id).ToListAsync(ct);

        foreach (var id in recipients)
            Add(id, type, title, message, link);
    }
}
