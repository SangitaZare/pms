using Microsoft.EntityFrameworkCore;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Attendance;

/// <summary>What the company calendar and approved leaves say about a range of days, loaded once for a whole report.</summary>
internal sealed class DayContext
{
    private readonly HashSet<DateOnly> _holidays;
    private readonly ILookup<int, LeaveRequest> _leavesByEmployee;

    private DayContext(HashSet<DateOnly> holidays, ILookup<int, LeaveRequest> leavesByEmployee)
    {
        _holidays = holidays;
        _leavesByEmployee = leavesByEmployee;
    }

    public readonly record struct Facts(bool NonWorkingDay, bool FullDayLeave, bool HalfDayLeave, bool FirstHalfLeave = false);

    public static async Task<DayContext> LoadAsync(PmsDbContext db, DateOnly from, DateOnly to, IReadOnlyCollection<int>? employeeIds, CancellationToken ct)
    {
        var events = await db.CalendarEvents.AsNoTracking()
            .Where(e => e.EventType == CalendarEventType.Holiday && e.StartDate <= to && e.EndDate >= from)
            .Select(e => new { e.StartDate, e.EndDate })
            .ToListAsync(ct);

        var holidays = new HashSet<DateOnly>();
        foreach (var e in events)
            for (var d = e.StartDate; d <= e.EndDate; d = d.AddDays(1))
                holidays.Add(d);

        var leaves = db.LeaveRequests.AsNoTracking()
            .Where(l => l.Status == LeaveStatus.Approved && l.FromDate <= to && l.ToDate >= from);
        if (employeeIds is not null)
            leaves = leaves.Where(l => employeeIds.Contains(l.EmployeeId));

        return new DayContext(holidays, (await leaves.ToListAsync(ct)).ToLookup(l => l.EmployeeId));
    }

    public bool IsNonWorkingDay(DateOnly date) => DayStatusCalculator.IsWeekend(date) || _holidays.Contains(date);

    /// <summary>Leave only counts on a working day: a Friday-to-Monday leave does not turn the weekend into leave days.</summary>
    public Facts For(int employeeId, DateOnly date)
    {
        var nonWorking = IsNonWorkingDay(date);
        if (nonWorking)
            return new Facts(true, false, false);

        var leave = _leavesByEmployee[employeeId].FirstOrDefault(l => l.FromDate <= date && date <= l.ToDate);
        return new Facts(false, leave is { IsHalfDay: false }, leave is { IsHalfDay: true }, leave is { IsHalfDay: true, HalfDaySession: HalfDaySession.FirstHalf });
    }
}
