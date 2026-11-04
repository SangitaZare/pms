using System.Text.Json;
using Pms.Domain.Enums;

namespace Pms.Application.Attendance;

/// <summary>Where the employee is in their day. The work timer runs only while Working.</summary>
public enum DayState
{
    NotCheckedIn,
    Working,
    OnBreak,
    CheckedOut,
    MissedCheckout
}

/// <summary>One row of the HR live table.</summary>
public enum LiveState
{
    NotCheckedIn,
    Working,
    OnBreak,
    CheckedOut,
    OnLeave,
    MissedCheckout,
    NonWorkingDay
}

public record StartBreakRequest(BreakType Type);

/// <summary>Set ConfirmShortDay after the user has accepted the "Today will be marked Short Day" prompt.</summary>
public record CheckOutRequest(bool ConfirmShortDay = false);

/// <summary>A break. For a running break, Minutes and ExceededLimit are as of the server's current time.</summary>
public record BreakDto(int Id, BreakType Type, DateTime StartUtc, DateTime? EndUtc, int Minutes, int? LimitMinutes, bool ExceededLimit, bool IsRunning);

/// <summary>Everything the timer, progress ring and action button need. All instants are UTC; the app shows them in IST.</summary>
public record TodayAttendanceDto(
    DateOnly Date,
    DateTime ServerNowUtc,
    DayState State,
    AttendanceStatus? Status,
    bool IsNonWorkingDay,
    bool OnLeaveToday,
    bool HasHalfDayLeave,
    int? RecordId,
    DateTime? CheckInUtc,
    DateTime? CheckOutUtc,
    int WorkedSeconds,
    int WorkedMinutes,
    int BreakMinutes,
    int RequiredMinutes,
    int RemainingMinutes,
    DateTime? ExpectedLeaveTimeUtc,
    AttendanceStatus? ProjectedStatus,
    IReadOnlyList<BreakDto> Breaks,
    bool IsLate = false);

public record AttendanceDayDto(
    DateOnly Date,
    int? RecordId,
    DateTime? CheckInUtc,
    DateTime? CheckOutUtc,
    int? BreakMinutes,
    int? WorkedMinutes,
    AttendanceStatus Status,
    bool IsCorrected,
    bool BreakLimitExceeded,
    bool IsLate = false);

public record TimesheetSummary(
    int FullDays, int ShortDays, int HalfDays, int AbsentDays, int LeaveDays, int ExtraDays, int MissedCheckouts, int TotalWorkedMinutes, int LateDays = 0);

/// <summary>Newest day first, from the 1st (or the joining date) up to today.</summary>
public record TimesheetDto(string Month, IReadOnlyList<AttendanceDayDto> Rows, TimesheetSummary Summary);

public record LiveAttendanceQuery(string? Search = null, int? DepartmentId = null);

public record LiveRowDto(
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    string Department,
    DateTime? CheckInUtc,
    LiveState State,
    int WorkedMinutes,
    int BreakMinutes);

/// <summary>CheckedIn includes people on a break or already checked out; NotCheckedIn excludes people on leave.</summary>
public record LiveSummaryDto(int ActiveEmployees, int CheckedIn, int OnBreak, int OnLeave, int NotCheckedIn, bool IsNonWorkingDay);

public record LiveAttendanceDto(DateTime AsOfUtc, LiveSummaryDto Summary, IReadOnlyList<LiveRowDto> Rows);

public record AttendanceReportQuery(
    DateOnly From,
    DateOnly To,
    int? EmployeeId = null,
    AttendanceStatus? Status = null,
    int Page = 1,
    int PageSize = 50,
    bool LateOnly = false);

/// <summary>RecordId is null for a day with no record (Absent or On Leave worked out from the calendar).</summary>
public record AttendanceReportRowDto(
    int? RecordId,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    DateOnly Date,
    DateTime? CheckInUtc,
    DateTime? CheckOutUtc,
    int? BreakMinutes,
    int? WorkedMinutes,
    AttendanceStatus Status,
    bool IsCorrected,
    bool BreakLimitExceeded,
    bool IsLate = false);

public record LateSummaryRowDto(int EmployeeId, string EmployeeCode, string EmployeeName, string Department, int DaysWorked, int LateDays);

/// <summary>LateAfterMinutes is the current cut-off (minutes after midnight, IST); 1440 means late marks are off. Most late days first.</summary>
public record LateSummaryDto(string Month, int LateAfterMinutes, IReadOnlyList<LateSummaryRowDto> Rows);

public record CorrectionDto(int Id, string CorrectedBy, DateTime CorrectedAtUtc, string Reason, JsonElement OldValues, JsonElement NewValues);

public record AttendanceDetailDto(
    int RecordId,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    DateOnly Date,
    DateTime CheckInUtc,
    DateTime? CheckOutUtc,
    int WorkedMinutes,
    int BreakMinutes,
    AttendanceStatus Status,
    bool IsCorrected,
    IReadOnlyList<BreakDto> Breaks,
    IReadOnlyList<CorrectionDto> Corrections);

/// <summary>Include the offset on every time (Z or +05:30) so there is no doubt which instant is meant.</summary>
public record CorrectedBreak(BreakType Type, DateTimeOffset Start, DateTimeOffset End);

public record CorrectAttendanceRequest(
    DateTimeOffset CheckIn,
    DateTimeOffset CheckOut,
    IReadOnlyList<CorrectedBreak>? Breaks,
    string Reason);

/// <summary>One weekday of the employee's week. Target is zero on holidays, leave days and days before joining.</summary>
public record WeekDayDto(DateOnly Date, int WorkedMinutes, int TargetMinutes, AttendanceStatus? Status, bool IsToday, bool IsFuture);

/// <summary>Monday to Friday of the current IST week, e.g. "32h 10m of 40h".</summary>
public record WeekSummaryDto(DateOnly From, DateOnly To, IReadOnlyList<WeekDayDto> Days, int WorkedMinutes, int TargetMinutes);
