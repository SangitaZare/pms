using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Announcements;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Announcements;

public class AnnouncementService(
    PmsDbContext db,
    ICurrentUser caller,
    INotificationPublisher notifier,
    TimeProvider clock,
    ILogger<AnnouncementService> log) : IAnnouncementService
{
    private DateOnly Today => IstTime.ToIstDate(clock.GetUtcNow().UtcDateTime);

    public async Task<IReadOnlyList<AnnouncementDto>> GetAsync(AnnouncementQuery query, CancellationToken ct = default)
    {
        var today = Today;
        var items = db.Announcements.AsNoTracking().AsQueryable();

        // Only HR and Admin can look back at expired announcements; an Employee always gets the current ones.
        var canSeeExpired = caller.IsInRole(Roles.HR) || caller.IsInRole(Roles.Admin);
        if (!(query.IncludeExpired && canSeeExpired))
            items = items.Where(a => a.ExpiresOn == null || a.ExpiresOn >= today);

        var rows = await items
            .OrderByDescending(a => a.IsPinned).ThenByDescending(a => a.CreatedAtUtc).ThenByDescending(a => a.Id)
            .Take(query.Take).ToListAsync(ct);

        var names = await NamesAsync(rows.Select(a => a.CreatedByEmployeeId), ct);
        return rows.Select(a => ToDto(a, names, today)).ToList();
    }

    public async Task<AnnouncementDto> CreateAsync(SaveAnnouncementRequest request, CancellationToken ct = default)
    {
        EnsureLastDayNotInPast(request.ExpiresOn, current: null);
        var announcement = new Announcement { CreatedByEmployeeId = caller.EmployeeId };
        Apply(announcement, request);
        db.Announcements.Add(announcement);

        // One notification per person, in the same save as the announcement, so nobody is told about something that was not posted.
        await notifier.AddForEveryoneAsync(NotificationType.Announcement, "New announcement", $"New announcement: {announcement.Title}", "/announcements",
            exceptEmployeeId: caller.EmployeeId, ct: ct);

        await db.SaveChangesAsync(ct);
        log.LogInformation("Announcement {Id} posted by {CallerEmployeeId}", announcement.Id, caller.EmployeeId);
        return await ToDtoAsync(announcement, ct);
    }

    public async Task<AnnouncementDto> UpdateAsync(int id, SaveAnnouncementRequest request, CancellationToken ct = default)
    {
        var announcement = await db.Announcements.SingleOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new NotFoundException("Announcement not found.");

        EnsureLastDayNotInPast(request.ExpiresOn, current: announcement.ExpiresOn);
        Apply(announcement, request);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(announcement, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var announcement = await db.Announcements.SingleOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new NotFoundException("Announcement not found.");

        db.Announcements.Remove(announcement);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Announcement {Id} deleted by {CallerEmployeeId}", id, caller.EmployeeId);
    }

    // ---------- helpers ----------

    // Today counts: it is shown through the end of that day. A date already in the past is accepted only when it is the
    // announcement's current end date, so HR can still fix the title or text of one that has expired.
    private void EnsureLastDayNotInPast(DateOnly? requested, DateOnly? current)
    {
        if (requested is { } day && day < Today && day != current)
            throw new ValidationAppException("expiresOn", "The last day shown cannot be in the past.");
    }

    private static void Apply(Announcement announcement, SaveAnnouncementRequest request)
    {
        announcement.Title = EmployeeText.Squash(request.Title);
        announcement.Body = request.Body.Trim();   // line breaks inside the text are kept
        announcement.IsPinned = request.IsPinned;
        announcement.ExpiresOn = request.ExpiresOn;
    }

    private async Task<Dictionary<int, string>> NamesAsync(IEnumerable<int> employeeIds, CancellationToken ct)
    {
        var ids = employeeIds.Distinct().ToList();
        return await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName }).ToDictionaryAsync(e => e.Id, e => e.Name, ct);
    }

    private async Task<AnnouncementDto> ToDtoAsync(Announcement a, CancellationToken ct) =>
        ToDto(a, await NamesAsync([a.CreatedByEmployeeId], ct), Today);

    private static AnnouncementDto ToDto(Announcement a, Dictionary<int, string> names, DateOnly today) =>
        new(a.Id, a.Title, a.Body, a.IsPinned, a.ExpiresOn, a.ExpiresOn is { } last && last < today,
            names.GetValueOrDefault(a.CreatedByEmployeeId, string.Empty), a.CreatedAtUtc, a.UpdatedAtUtc);
}
