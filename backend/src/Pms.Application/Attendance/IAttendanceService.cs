using Pms.Application.Employees;
using Pms.Domain.Enums;

namespace Pms.Application.Attendance;

public interface IAttendanceService
{
    // The signed-in employee's own day
    Task<TodayAttendanceDto> GetTodayAsync(CancellationToken ct = default);
    Task<TodayAttendanceDto> CheckInAsync(CancellationToken ct = default);
    Task<TodayAttendanceDto> StartBreakAsync(BreakType type, CancellationToken ct = default);
    Task<TodayAttendanceDto> EndBreakAsync(CancellationToken ct = default);

    /// <summary>Ends the day. Below the daily target it asks for confirmation first, unless confirmShortDay is set.</summary>
    Task<TodayAttendanceDto> CheckOutAsync(bool confirmShortDay, CancellationToken ct = default);

    /// <summary>The signed-in employee's month, as "yyyy-MM" (the current month when null).</summary>
    Task<TimesheetDto> GetMyTimesheetAsync(string? month, CancellationToken ct = default);

    /// <summary>The current week, Monday to Friday: worked minutes per day against each day's target.</summary>
    Task<WeekSummaryDto> GetMyWeekAsync(CancellationToken ct = default);

    // HR and Admin
    Task<LiveAttendanceDto> GetLiveAsync(LiveAttendanceQuery query, CancellationToken ct = default);
    Task<PagedResult<AttendanceReportRowDto>> GetReportAsync(AttendanceReportQuery query, CancellationToken ct = default);

    /// <summary>The same rows as the report, all of them rather than one page, as a UTF-8 CSV file.</summary>
    Task<byte[]> ExportReportCsvAsync(AttendanceReportQuery query, CancellationToken ct = default);

    /// <summary>For each employee with attendance in the month (as "yyyy-MM", the current month when null): days worked and how many were late.</summary>
    Task<LateSummaryDto> GetLateSummaryAsync(string? month, CancellationToken ct = default);

    Task<AttendanceDetailDto> GetDetailAsync(int recordId, CancellationToken ct = default);

    /// <summary>Replaces check-in, check-out and breaks with a mandatory reason; keeps old and new values and notifies the employee.</summary>
    Task<AttendanceDetailDto> CorrectAsync(int recordId, CorrectAttendanceRequest request, CancellationToken ct = default);
}

/// <summary>Closes days still open at 11:59 PM IST as Missed Checkout. Run by a background job and safe to run repeatedly.</summary>
public interface IMissedCheckoutProcessor
{
    /// <summary>Returns how many days were closed.</summary>
    Task<int> CloseStaleDaysAsync(CancellationToken ct = default);
}
