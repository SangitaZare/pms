using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Calendar;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Calendar;

public class CalendarService(
    PmsDbContext db,
    ICurrentUser caller,
    INotificationPublisher notifier,
    TimeProvider clock,
    ILogger<CalendarService> log) : ICalendarService
{
    private const int MaxUpcoming = 20;

    private DateOnly Today => IstTime.ToIstDate(clock.GetUtcNow().UtcDateTime);

    public async Task<IReadOnlyList<CalendarItemDto>> GetAsync(CalendarQuery query, CancellationToken ct = default)
    {
        var items = new List<CalendarItemDto>();

        var events = await db.CalendarEvents.AsNoTracking()
            .Where(e => e.StartDate <= query.To && e.EndDate >= query.From).ToListAsync(ct);
        items.AddRange(events.Select(e => new CalendarItemDto(
            e.EventType == CalendarEventType.Holiday ? CalendarItemKind.Holiday : CalendarItemKind.Event,
            e.Id, e.Title, e.StartDate, e.EndDate, null, e.Description, null, false)));

        items.AddRange(await LeaveItemsAsync(query, ct));
        items.AddRange(await PeopleItemsAsync(query, ct));

        return items.OrderBy(i => i.Start).ThenBy(i => i.Kind).ThenBy(i => i.Title).ToList();
    }

    public async Task<IReadOnlyList<CalendarItemDto>> GetUpcomingAsync(int take, CalendarItemKind? kind = null, CancellationToken ct = default)
    {
        if (take is < 1 or > MaxUpcoming)
            throw new ValidationAppException("take", $"Ask for between 1 and {MaxUpcoming} items.");
        if (kind is not (null or CalendarItemKind.Holiday or CalendarItemKind.Event))
            throw new ValidationAppException("kind", "Choose Holiday or Event.");

        var today = Today;
        var upcoming = db.CalendarEvents.AsNoTracking().Where(e => e.EndDate >= today);
        if (kind == CalendarItemKind.Holiday)
            upcoming = upcoming.Where(e => e.EventType == CalendarEventType.Holiday);
        else if (kind == CalendarItemKind.Event)
            upcoming = upcoming.Where(e => e.EventType == CalendarEventType.Event);

        var events = await upcoming.OrderBy(e => e.StartDate).ThenBy(e => e.EndDate).ThenBy(e => e.Title).Take(take).ToListAsync(ct);

        return events.Select(e => new CalendarItemDto(
            e.EventType == CalendarEventType.Holiday ? CalendarItemKind.Holiday : CalendarItemKind.Event,
            e.Id, e.Title, e.StartDate, e.EndDate, null, e.Description, null, false)).ToList();
    }

    // ---------- create, update, delete ----------

    public async Task<CalendarEventDto> CreateEventAsync(SaveCalendarEventRequest request, CancellationToken ct = default)
    {
        var title = EmployeeText.Squash(request.Title);
        await EnsureNotDuplicateAsync(title, request, exceptId: null, ct);

        var calendarEvent = new CalendarEvent
        {
            Title = title,
            EventType = request.Type,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Description = NormalizeDescription(request.Description),
            CreatedByEmployeeId = caller.EmployeeId
        };
        db.CalendarEvents.Add(calendarEvent);

        if (request.Type == CalendarEventType.Holiday)
            await RecountLeavesAsync(request.StartDate, request.EndDate, exceptEventId: null, newRange: (request.StartDate, request.EndDate), ct);

        var noun = request.Type == CalendarEventType.Holiday ? "holiday" : "event";
        await notifier.AddForEveryoneAsync(NotificationType.CalendarItemAdded, $"New {noun}",
            $"New {noun}: {title}, {DisplayText.DateRange(request.StartDate, request.EndDate)}", "/calendar", exceptEmployeeId: caller.EmployeeId, ct: ct);

        await SaveAsync(request.Type, ct);
        log.LogInformation("Calendar {Type} {Title} added by {CallerEmployeeId}", request.Type, title, caller.EmployeeId);
        return await ToDtoAsync(calendarEvent, ct);
    }

    public async Task<CalendarEventDto> UpdateEventAsync(int id, SaveCalendarEventRequest request, CancellationToken ct = default)
    {
        var calendarEvent = await db.CalendarEvents.SingleOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException("Calendar item not found.");

        var datesChanged = request.Type != calendarEvent.EventType || request.StartDate != calendarEvent.StartDate || request.EndDate != calendarEvent.EndDate;
        if (datesChanged && IsLocked(calendarEvent))
            throw new BusinessRuleException(LockedMessage, "holiday_started");

        var title = EmployeeText.Squash(request.Title);
        await EnsureNotDuplicateAsync(title, request, exceptId: id, ct);

        var wasHoliday = calendarEvent.EventType == CalendarEventType.Holiday;
        var oldStart = calendarEvent.StartDate;
        var oldEnd = calendarEvent.EndDate;

        calendarEvent.Title = title;
        calendarEvent.EventType = request.Type;
        calendarEvent.StartDate = request.StartDate;
        calendarEvent.EndDate = request.EndDate;
        calendarEvent.Description = NormalizeDescription(request.Description);

        var isHoliday = request.Type == CalendarEventType.Holiday;
        if (datesChanged && (wasHoliday || isHoliday))
        {
            // Moving, shrinking or dropping a holiday changes which days count as working days.
            // Look at everything the holiday covered before or covers now.
            var affected = new List<(DateOnly Start, DateOnly End)>();
            if (wasHoliday) affected.Add((oldStart, oldEnd));
            if (isHoliday) affected.Add((request.StartDate, request.EndDate));
            await RecountLeavesAsync(affected.Min(a => a.Start), affected.Max(a => a.End), exceptEventId: id,
                newRange: isHoliday ? (request.StartDate, request.EndDate) : null, ct);
        }

        await SaveAsync(request.Type, ct);
        return await ToDtoAsync(calendarEvent, ct);
    }

    public async Task DeleteEventAsync(int id, CancellationToken ct = default)
    {
        var calendarEvent = await db.CalendarEvents.SingleOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new NotFoundException("Calendar item not found.");
        if (IsLocked(calendarEvent))
            throw new BusinessRuleException(LockedMessage, "holiday_started");

        if (calendarEvent.EventType == CalendarEventType.Holiday)
            await RecountLeavesAsync(calendarEvent.StartDate, calendarEvent.EndDate, exceptEventId: id, newRange: null, ct);

        db.CalendarEvents.Remove(calendarEvent);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Calendar item {Id} deleted by {CallerEmployeeId}", id, caller.EmployeeId);
    }

    // ---------- helpers ----------

    private const string LockedMessage =
        "A holiday that has already started can only have its title and description changed, because attendance and leave counts depend on its dates.";

    /// <summary>Changing a holiday that has started would quietly turn days already worked or taken as leave into something else.</summary>
    private bool IsLocked(CalendarEvent e) => e.EventType == CalendarEventType.Holiday && e.StartDate <= Today;

    private async Task<IEnumerable<CalendarItemDto>> LeaveItemsAsync(CalendarQuery query, CancellationToken ct)
    {
        var leaves = from l in db.LeaveRequests.AsNoTracking()
                     join t in db.LeaveTypes on l.LeaveTypeId equals t.Id
                     join e in db.Employees on l.EmployeeId equals e.Id
                     where l.Status == LeaveStatus.Approved && l.FromDate <= query.To && l.ToDate >= query.From
                     select new { l.Id, l.EmployeeId, l.FromDate, l.ToDate, l.IsHalfDay, Type = t.Name, e.FirstName, e.LastName };

        // An Employee sees only their own leave; HR and Admin see everyone's.
        if (!caller.IsInRole(Roles.HR) && !caller.IsInRole(Roles.Admin))
        {
            var me = caller.EmployeeId;
            leaves = leaves.Where(l => l.EmployeeId == me);
        }

        var list = await leaves.ToListAsync(ct);
        return list.Select(l => new CalendarItemDto(CalendarItemKind.Leave, l.Id, $"{l.FirstName} {l.LastName}", l.FromDate, l.ToDate,
            l.IsHalfDay ? $"{l.Type} · half day" : l.Type, null, l.EmployeeId, l.EmployeeId == caller.EmployeeId));
    }

    /// <summary>Birthdays and work anniversaries come straight from the employee records, so they are never stored and never go stale.</summary>
    private async Task<IEnumerable<CalendarItemDto>> PeopleItemsAsync(CalendarQuery query, CancellationToken ct)
    {
        var people = await db.Employees.AsNoTracking().Where(e => e.IsActive)
            .Select(e => new { e.Id, e.FirstName, e.LastName, e.DateOfBirth, e.DateOfJoining }).ToListAsync(ct);

        var items = new List<CalendarItemDto>();
        for (var year = query.From.Year; year <= query.To.Year; year++)
        {
            foreach (var p in people)
            {
                var name = $"{p.FirstName} {p.LastName}";
                var birthday = InYear(p.DateOfBirth, year);
                if (birthday >= query.From && birthday <= query.To && birthday >= p.DateOfJoining)
                    items.Add(new CalendarItemDto(CalendarItemKind.Birthday, null, name, birthday, birthday, null, null, p.Id, p.Id == caller.EmployeeId));

                var years = year - p.DateOfJoining.Year;
                var anniversary = InYear(p.DateOfJoining, year);
                if (years >= 1 && anniversary >= query.From && anniversary <= query.To)
                    items.Add(new CalendarItemDto(CalendarItemKind.Anniversary, null, name, anniversary, anniversary,
                        years == 1 ? "1 year" : $"{years} years", null, p.Id, p.Id == caller.EmployeeId));
            }
        }

        return items;
    }

    /// <summary>The same day and month in another year. A 29 February falls on the 28th in years without one.</summary>
    private static DateOnly InYear(DateOnly date, int year) =>
        date.Month == 2 && date.Day == 29 && !DateTime.IsLeapYear(year) ? new DateOnly(year, 2, 28) : new DateOnly(year, date.Month, date.Day);

    private async Task EnsureNotDuplicateAsync(string title, SaveCalendarEventRequest request, int? exceptId, CancellationToken ct)
    {
        var lower = title.ToLower();
        var exists = await db.CalendarEvents.AnyAsync(e => e.Id != exceptId && e.EventType == request.Type
            && e.StartDate == request.StartDate && e.EndDate == request.EndDate && e.Title.ToLower() == lower, ct);
        if (exists)
            throw new ValidationAppException("title", $"This {(request.Type == CalendarEventType.Holiday ? "holiday" : "event")} is already on the calendar for these dates.");
    }

    /// <summary>
    /// Leave day counts skip holidays, so when a holiday is added, moved or removed the pending and approved leave
    /// around it is counted again. Done in the same save as the change, against the holidays as they will be afterwards.
    /// </summary>
    private async Task RecountLeavesAsync(DateOnly from, DateOnly to, int? exceptEventId, (DateOnly Start, DateOnly End)? newRange, CancellationToken ct)
    {
        var leaves = await db.LeaveRequests
            .Where(l => (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved) && l.FromDate <= to && l.ToDate >= from)
            .ToListAsync(ct);
        if (leaves.Count == 0)
            return;

        var low = leaves.Min(l => l.FromDate);
        var high = leaves.Max(l => l.ToDate);
        var others = await db.CalendarEvents.AsNoTracking()
            .Where(e => e.EventType == CalendarEventType.Holiday && e.Id != exceptEventId && e.StartDate <= high && e.EndDate >= low)
            .Select(e => new { e.StartDate, e.EndDate }).ToListAsync(ct);

        var ranges = others.Select(o => (o.StartDate, o.EndDate)).ToList();
        if (newRange is { } added)
            ranges.Add((added.Start, added.End));
        var holidays = LeaveDayCalculator.ExpandHolidays(ranges);

        foreach (var leave in leaves)
        {
            var days = LeaveDayCalculator.CountWorkingDays(leave.FromDate, leave.ToDate, holidays, leave.IsHalfDay);
            if (days == leave.TotalDays)
                continue;

            log.LogInformation("Leave {LeaveId} recounted from {Old} to {New} day(s) after a holiday change", leave.Id, leave.TotalDays, days);
            leave.TotalDays = days;
        }
    }

    private async Task SaveAsync(CalendarEventType type, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, "IX_CalendarEvents_EventType_StartDate_EndDate_Title"))
        {
            db.ChangeTracker.Clear();
            throw new ValidationAppException("title",
                $"This {(type == CalendarEventType.Holiday ? "holiday" : "event")} is already on the calendar for these dates.");
        }
    }

    private async Task<CalendarEventDto> ToDtoAsync(CalendarEvent e, CancellationToken ct)
    {
        var creator = await db.Employees.AsNoTracking().Where(p => p.Id == e.CreatedByEmployeeId)
            .Select(p => p.FirstName + " " + p.LastName).SingleOrDefaultAsync(ct) ?? string.Empty;
        return new CalendarEventDto(e.Id, e.Title, e.EventType, e.StartDate, e.EndDate, e.Description, creator, e.CreatedAtUtc, IsLocked(e));
    }

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
