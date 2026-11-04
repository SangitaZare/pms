using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Pms.Application.Attendance;
using Pms.Application.Employees;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/attendance")]
public class AttendanceController(IAttendanceService attendance) : ControllerBase
{
    private const string Staff = $"{Roles.Employee},{Roles.HR}";
    private const string Managers = $"{Roles.HR},{Roles.Admin}";

    /// <summary>Today's state for the timer: status, worked time, breaks and the expected leave time.</summary>
    [HttpGet("today")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<TodayAttendanceDto>> Today(CancellationToken ct) =>
        await attendance.GetTodayAsync(ct);

    /// <summary>Start the day. Once per day.</summary>
    [HttpPost("check-in")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<TodayAttendanceDto>> CheckIn(CancellationToken ct) =>
        await attendance.CheckInAsync(ct);

    /// <summary>Start a break (Lunch, Tea or Personal). The work timer pauses.</summary>
    [HttpPost("breaks/start")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<TodayAttendanceDto>> StartBreak(StartBreakRequest request, CancellationToken ct) =>
        await attendance.StartBreakAsync(request.Type, ct);

    /// <summary>End the running break. The work timer resumes.</summary>
    [HttpPost("breaks/end")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<TodayAttendanceDto>> EndBreak(CancellationToken ct) =>
        await attendance.EndBreakAsync(ct);

    /// <summary>
    /// End the day. Below the daily target this answers 409 "confirmation_required" with the question to show;
    /// repeat the call with confirmShortDay=true to go ahead.
    /// </summary>
    [HttpPost("check-out")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<TodayAttendanceDto>> CheckOut(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CheckOutRequest? request, CancellationToken ct) =>
        await attendance.CheckOutAsync(request?.ConfirmShortDay ?? false, ct);

    /// <summary>Own monthly timesheet, e.g. ?month=2026-11 (current month when omitted).</summary>
    [HttpGet("my")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<TimesheetDto>> My([FromQuery] string? month, CancellationToken ct) =>
        await attendance.GetMyTimesheetAsync(month, ct);

    /// <summary>Everyone's status today, with the tile counts.</summary>
    [HttpGet("live")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<LiveAttendanceDto>> Live([FromQuery] LiveAttendanceQuery query, CancellationToken ct) =>
        await attendance.GetLiveAsync(query, ct);

    /// <summary>Attendance for a date range (at most 93 days), including derived Absent and On Leave days.</summary>
    [HttpGet("report")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<PagedResult<AttendanceReportRowDto>>> Report([FromQuery] AttendanceReportQuery query, CancellationToken ct) =>
        await attendance.GetReportAsync(query, ct);

    /// <summary>Days worked and late arrivals per employee for a month, e.g. ?month=2026-11 (the current month when omitted). Most late days first.</summary>
    [HttpGet("late-summary")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<LateSummaryDto>> LateSummary([FromQuery] string? month, CancellationToken ct) =>
        await attendance.GetLateSummaryAsync(month, ct);

    /// <summary>The report as a CSV file (opens in Excel): same filters and range limit, every matching row, no paging.</summary>
    [HttpGet("export")]
    [Authorize(Roles = Managers)]
    public async Task<FileContentResult> Export([FromQuery] AttendanceReportQuery query, CancellationToken ct) =>
        File(await attendance.ExportReportCsvAsync(query, ct), "text/csv; charset=utf-8", $"attendance_{query.From:yyyy-MM-dd}_to_{query.To:yyyy-MM-dd}.csv");

    /// <summary>One day with its breaks and correction history.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<AttendanceDetailDto>> Detail(int id, CancellationToken ct) =>
        await attendance.GetDetailAsync(id, ct);

    /// <summary>Correct check-in, check-out and breaks with a mandatory reason. The employee is notified.</summary>
    [HttpPut("{id:int}/correction")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<AttendanceDetailDto>> Correct(int id, CorrectAttendanceRequest request, CancellationToken ct) =>
        await attendance.CorrectAsync(id, request, ct);
}
