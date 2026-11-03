using FluentValidation;
using Pms.Application.Attendance;
using Pms.Application.Calendar;
using Pms.Application.Common;
using Pms.Application.Leaves;
using Pms.Domain.Common;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Application.Dashboard;

public interface IDashboardService
{
    Task<EmployeeDashboardDto> GetEmployeeAsync(CancellationToken ct = default);
    Task<HrDashboardDto> GetHrAsync(HrDashboardQuery query, CancellationToken ct = default);
}

public class HrDashboardQueryValidator : AbstractValidator<HrDashboardQuery>
{
    public HrDashboardQueryValidator() =>
        RuleFor(x => x.Search).MaximumLength(100).WithMessage("Search text is too long.");
}

/// <summary>
/// The dashboards are assembled from the attendance, leave and calendar services rather than from their own queries,
/// so a number here can never disagree with the screen it summarises.
/// </summary>
public class DashboardService(
    IAttendanceService attendance,
    ILeaveService leaves,
    ICalendarService calendar,
    ICurrentUser caller,
    TimeProvider clock) : IDashboardService
{
    private const int PendingShown = 5;
    private const int RecentRequests = 5;
    private const int UpcomingHolidayCount = 3;
    private const int UpcomingHrCount = 5;
    private const int PeopleWindowDays = 30;
    private const int PeopleShown = 10;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => IstTime.ToIstDate(Now);

    public async Task<EmployeeDashboardDto> GetEmployeeAsync(CancellationToken ct = default)
    {
        var today = await attendance.GetTodayAsync(ct);
        var week = await attendance.GetMyWeekAsync(ct);
        var balance = await leaves.GetBalanceAsync(null, ct);
        var mine = await leaves.GetMyAsync(null, ct);
        var holidays = await calendar.GetUpcomingAsync(UpcomingHolidayCount, CalendarItemKind.Holiday, ct);

        // "Days available" adds up the types that have a limit; unpaid leave has none to add.
        var available = balance.Balances.Where(b => b.Available is not null).Sum(b => Math.Max(0, b.Available!.Value));

        return new EmployeeDashboardDto(
            today.Date, today, week, balance.Balances, available,
            mine.Count(l => l.Status == LeaveStatus.Pending), holidays, mine.Take(RecentRequests).ToList());
    }

    public async Task<HrDashboardDto> GetHrAsync(HrDashboardQuery query, CancellationToken ct = default)
    {
        var today = Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));

        // The tiles are always company-wide; the table narrows only when a filter is given.
        var everyone = await attendance.GetLiveAsync(new LiveAttendanceQuery(), ct);
        var filtered = string.IsNullOrWhiteSpace(query.Search) && query.DepartmentId is null
            ? everyone
            : await attendance.GetLiveAsync(new LiveAttendanceQuery(query.Search, query.DepartmentId), ct);

        var pending = await leaves.ListAsync(new LeaveListQuery(LeaveStatus.Pending, null, 1, PendingShown), ct);

        var onLeaveThisWeek = await leaves.GetOnLeaveAsync(monday, monday.AddDays(6), ct);
        // On a weekend or holiday nobody is "on leave today", even if their leave runs across it.
        var onLeaveToday = everyone.Summary.IsNonWorkingDay
            ? []
            : onLeaveThisWeek.Where(l => l.From <= today && l.To >= today).ToList();

        var holidays = await calendar.GetUpcomingAsync(UpcomingHrCount, null, ct);
        var people = await calendar.GetAsync(new CalendarQuery(today, today.AddDays(PeopleWindowDays)), ct);

        var myToday = caller.IsInRole(Roles.HR) ? await attendance.GetTodayAsync(ct) : null;

        return new HrDashboardDto(
            today, Now,
            new HrTilesDto(everyone.Summary.ActiveEmployees, everyone.Summary.CheckedIn, everyone.Summary.OnBreak,
                everyone.Summary.OnLeave, everyone.Summary.NotCheckedIn, pending.Total, everyone.Summary.IsNonWorkingDay),
            filtered.Rows, pending.Items, onLeaveToday, onLeaveThisWeek, holidays,
            people.Where(p => p.Kind == CalendarItemKind.Birthday).Take(PeopleShown).ToList(),
            people.Where(p => p.Kind == CalendarItemKind.Anniversary).Take(PeopleShown).ToList(),
            myToday);
    }
}
