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
            // The column holds 500 characters; a long HR comment must never make the save fail.
            Message = message.Length <= 500 ? message : message[..497] + "...",
            Link = link
        });

    public Task AddForHrAsync(NotificationType type, string title, string message, string? link = null, int? exceptEmployeeId = null, CancellationToken ct = default) =>
        AddForRoleAsync(Roles.HR, type, title, message, link, exceptEmployeeId, ct);

    public async Task AddForEveryoneAsync(NotificationType type, string title, string message, string? link = null, int? exceptEmployeeId = null, CancellationToken ct = default)
    {
        var recipients = await db.Employees.AsNoTracking()
            .Where(e => e.IsActive && e.Id != exceptEmployeeId)
            .Select(e => e.Id).ToListAsync(ct);

        foreach (var id in recipients)
            Add(id, type, title, message, link);
    }

    public Task AddForAdminsAsync(NotificationType type, string title, string message, string? link = null, CancellationToken ct = default) =>
        AddForRoleAsync(Roles.Admin, type, title, message, link, null, ct);

    private async Task AddForRoleAsync(string role, NotificationType type, string title, string message, string? link, int? exceptEmployeeId, CancellationToken ct)
    {
        var recipients = await (
            from e in db.Employees.AsNoTracking()
            join ur in db.UserRoles on e.UserId equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            where e.IsActive && r.Name == role && e.Id != exceptEmployeeId
            select e.Id).ToListAsync(ct);

        foreach (var id in recipients)
            Add(id, type, title, message, link);
    }
}
