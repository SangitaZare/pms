using Pms.Application.Attendance;
using Pms.Application.Calendar;
using Pms.Application.Leaves;

namespace Pms.Application.Dashboard;

/// <summary>Everything the employee dashboard shows. HR use it too, for their own attendance.</summary>
public record EmployeeDashboardDto(
    DateOnly Date,
    TodayAttendanceDto Today,
    WeekSummaryDto Week,
    IReadOnlyList<LeaveBalanceDto> LeaveBalances,
    decimal TotalLeaveAvailable,
    int PendingLeaveRequests,
    IReadOnlyList<CalendarItemDto> UpcomingHolidays,
    IReadOnlyList<LeaveRequestDto> RecentLeaveRequests);

/// <summary>Search and department narrow the live table only; the tiles always describe the whole company.</summary>
public record HrDashboardQuery(string? Search = null, int? DepartmentId = null);

public record HrTilesDto(int ActiveEmployees, int CheckedIn, int OnBreak, int OnLeave, int NotCheckedIn, int PendingLeaveRequests, bool IsNonWorkingDay);

/// <summary>MyToday is HR's own attendance card; it is null for an Admin, who does not clock in.</summary>
public record HrDashboardDto(
    DateOnly Date,
    DateTime AsOfUtc,
    HrTilesDto Tiles,
    IReadOnlyList<LiveRowDto> LiveAttendance,
    IReadOnlyList<LeaveRequestDto> PendingRequests,
    IReadOnlyList<OnLeaveDto> OnLeaveToday,
    IReadOnlyList<OnLeaveDto> OnLeaveThisWeek,
    IReadOnlyList<CalendarItemDto> UpcomingHolidays,
    IReadOnlyList<CalendarItemDto> UpcomingBirthdays,
    IReadOnlyList<CalendarItemDto> UpcomingAnniversaries,
    TodayAttendanceDto? MyToday);
