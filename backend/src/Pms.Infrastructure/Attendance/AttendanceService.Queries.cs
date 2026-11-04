using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Infrastructure.Attendance;

public partial class AttendanceService
{
    private static readonly Regex MonthPattern = new(@"^(?<y>\d{4})-(?<m>0[1-9]|1[0-2])$", RegexOptions.Compiled);

    public async Task<TimesheetDto> GetMyTimesheetAsync(string? month, CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        var today = Today;
        var (first, last) = ParseMonth(month, today);
        await CloseStaleAsync(employee.Id, ct);

        // Nothing is shown before the joining date or after today.
        var from = first > employee.DateOfJoining ? first : employee.DateOfJoining;
        var upTo = last < today ? last : today;
        if (from > upTo)
            return new TimesheetDto($"{first:yyyy-MM}", [], new TimesheetSummary(0, 0, 0, 0, 0, 0, 0, 0));

        var now = Now;
        var settings = await settingsProvider.GetAsync(ct);
        var records = (await db.AttendanceRecords.AsNoTracking().Include(r => r.Breaks)
                .Where(r => r.EmployeeId == employee.Id && r.WorkDate >= from && r.WorkDate <= upTo).ToListAsync(ct))
            .ToDictionary(r => r.WorkDate);
        var days = await DayContext.LoadAsync(db, from, upTo, [employee.Id], ct);

        var rows = new List<AttendanceDayDto>();
        for (var date = upTo; date >= from; date = date.AddDays(-1))
        {
            if (records.TryGetValue(date, out var record))
            {
                rows.Add(ToDayRow(record, now));
                continue;
            }

            var facts = days.For(employee.Id, date);
            AttendanceStatus? status = facts.NonWorkingDay ? AttendanceStatus.HolidayWeekend
                : facts.FullDayLeave || facts.HalfDayLeave ? AttendanceStatus.OnLeave
                : date < today ? AttendanceStatus.Absent
                : null; // today, not checked in yet: the day is not over
            if (status is not null)
                rows.Add(new AttendanceDayDto(date, null, null, null, null, null, status.Value, false, false));
        }

        int Count(AttendanceStatus s) => rows.Count(r => r.Status == s);
        var summary = new TimesheetSummary(Count(AttendanceStatus.FullDay), Count(AttendanceStatus.ShortDay), Count(AttendanceStatus.HalfDay),
            Count(AttendanceStatus.Absent), Count(AttendanceStatus.OnLeave), Count(AttendanceStatus.ExtraDay),
            Count(AttendanceStatus.MissedCheckout), rows.Sum(r => r.WorkedMinutes ?? 0), rows.Count(r => r.IsLate));
        return new TimesheetDto($"{first:yyyy-MM}", rows, summary);
    }

    public async Task<WeekSummaryDto> GetMyWeekAsync(CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        await CloseStaleAsync(employee.Id, ct);

        var today = Today;
        var now = Now;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var friday = monday.AddDays(4);

        var settings = await settingsProvider.GetAsync(ct);
        var records = (await db.AttendanceRecords.AsNoTracking().Include(r => r.Breaks)
                .Where(r => r.EmployeeId == employee.Id && r.WorkDate >= monday && r.WorkDate <= friday).ToListAsync(ct))
            .ToDictionary(r => r.WorkDate);
        var days = await DayContext.LoadAsync(db, monday, friday, [employee.Id], ct);

        var rows = new List<WeekDayDto>();
        for (var i = 0; i < 5; i++)
        {
            var date = monday.AddDays(i);
            var facts = days.For(employee.Id, date);
            records.TryGetValue(date, out var record);

            // A day's target is the full day, half after a half-day leave, and nothing when it is off or before joining.
            var target = date < employee.DateOfJoining || facts.NonWorkingDay || facts.FullDayLeave ? 0
                : (int)Math.Ceiling(settings.RequiredWorkMinutes * (facts.HalfDayLeave ? 0.5 : 1.0));

            var worked = record is null ? 0 : ToDayRow(record, now).WorkedMinutes ?? 0;
            AttendanceStatus? status = record?.Status
                ?? (facts.NonWorkingDay ? AttendanceStatus.HolidayWeekend
                    : facts.FullDayLeave || facts.HalfDayLeave ? AttendanceStatus.OnLeave
                    : date < today && date >= employee.DateOfJoining ? AttendanceStatus.Absent
                    : null);

            rows.Add(new WeekDayDto(date, worked, target, status, date == today, date > today));
        }

        return new WeekSummaryDto(monday, friday, rows, rows.Sum(r => r.WorkedMinutes), rows.Sum(r => r.TargetMinutes));
    }

    public async Task<LiveAttendanceDto> GetLiveAsync(LiveAttendanceQuery query, CancellationToken ct = default)
    {
        await CloseStaleAsync(null, ct);
        var now = Now;
        var today = Today;

        var people = from e in db.Employees.AsNoTracking()
                     join ur in db.UserRoles on e.UserId equals ur.UserId
                     join r in db.Roles on ur.RoleId equals r.Id
                     where e.IsActive && e.DateOfJoining <= today && r.Name != Roles.Admin // Admin does not clock in
                     select e;
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLower();
            people = people.Where(e => (e.FirstName + " " + e.LastName).ToLower().Contains(term) || e.EmployeeCode.ToLower().Contains(term));
        }
        if (query.DepartmentId is { } departmentId)
            people = people.Where(e => e.DepartmentId == departmentId);

        var employees = await people.Include(e => e.Department).OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var records = (await db.AttendanceRecords.AsNoTracking().Include(r => r.Breaks)
                .Where(r => r.WorkDate == today && ids.Contains(r.EmployeeId)).ToListAsync(ct))
            .ToDictionary(r => r.EmployeeId);
        var days = await DayContext.LoadAsync(db, today, today, ids, ct);

        var rows = new List<LiveRowDto>(employees.Count);
        foreach (var e in employees)
        {
            var facts = days.For(e.Id, today);
            records.TryGetValue(e.Id, out var record);

            LiveState state;
            int worked = 0, breaks = 0;
            if (record is null)
            {
                state = facts.NonWorkingDay ? LiveState.NonWorkingDay : facts.FullDayLeave ? LiveState.OnLeave : LiveState.NotCheckedIn;
            }
            else
            {
                var running = record.Breaks.FirstOrDefault(b => b.EndUtc is null);
                var completed = record.Breaks.Where(b => b.EndUtc is not null).Sum(b => b.Minutes);
                breaks = completed + (running is null ? 0 : WorkTimeCalculator.MinutesBetween(running.StartUtc, now));
                if (record.Status == AttendanceStatus.MissedCheckout) state = LiveState.MissedCheckout;
                else if (record.CheckOutUtc is not null) { state = LiveState.CheckedOut; worked = record.WorkedMinutes; }
                else
                {
                    state = running is null ? LiveState.Working : LiveState.OnBreak;
                    worked = WorkTimeCalculator.LiveWorkedMinutes(record.CheckInUtc, now, completed, running?.StartUtc);
                }
            }

            rows.Add(new LiveRowDto(e.Id, e.EmployeeCode, e.FullName, e.Department?.Name ?? string.Empty, record?.CheckInUtc, state, worked, breaks));
        }

        var summary = new LiveSummaryDto(
            rows.Count,
            rows.Count(r => r.State is LiveState.Working or LiveState.OnBreak or LiveState.CheckedOut or LiveState.MissedCheckout),
            rows.Count(r => r.State == LiveState.OnBreak),
            rows.Count(r => r.State == LiveState.OnLeave),
            rows.Count(r => r.State == LiveState.NotCheckedIn),
            days.IsNonWorkingDay(today));
        return new LiveAttendanceDto(now, summary, rows);
    }

    public async Task<PagedResult<AttendanceReportRowDto>> GetReportAsync(AttendanceReportQuery query, CancellationToken ct = default)
    {
        var all = await BuildReportAsync(query, ct);
        var page = all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return new PagedResult<AttendanceReportRowDto>(page, all.Count, query.Page, query.PageSize);
    }

    public async Task<byte[]> ExportReportCsvAsync(AttendanceReportQuery query, CancellationToken ct = default) =>
        AttendanceCsv.Build(await BuildReportAsync(query, ct));

    /// <summary>Every row for the filters, newest day first. Paging and the CSV export both read from this, so they always agree.</summary>
    private async Task<List<AttendanceReportRowDto>> BuildReportAsync(AttendanceReportQuery query, CancellationToken ct)
    {
        await CloseStaleAsync(null, ct);
        var today = Today;
        var from = query.From;
        var to = query.To < today ? query.To : today; // there is nothing to report on the future
        if (to < from)
            return [];

        var people = from e in db.Employees.AsNoTracking()
                     join ur in db.UserRoles on e.UserId equals ur.UserId
                     join r in db.Roles on ur.RoleId equals r.Id
                     where e.DateOfJoining <= to && r.Name != Roles.Admin
                     select e;
        if (query.EmployeeId is { } employeeId)
            people = people.Where(e => e.Id == employeeId);
        var employees = await people.ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var byId = employees.ToDictionary(e => e.Id);

        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.WorkDate >= from && r.WorkDate <= to && ids.Contains(r.EmployeeId))
            .Select(r => new
            {
                r.Id, r.EmployeeId, r.WorkDate, r.CheckInUtc, r.CheckOutUtc, r.BreakMinutes, r.WorkedMinutes, r.Status, r.IsCorrected, r.IsLate,
                Exceeded = r.Breaks.Any(b => b.ExceededLimit)
            })
            .ToListAsync(ct);

        var rows = new List<AttendanceReportRowDto>();
        foreach (var r in records)
        {
            var e = byId[r.EmployeeId];
            var hasWorked = r.Status is not (AttendanceStatus.InProgress or AttendanceStatus.MissedCheckout);
            rows.Add(new AttendanceReportRowDto(r.Id, e.Id, e.EmployeeCode, e.FullName, r.WorkDate, r.CheckInUtc, r.CheckOutUtc,
                r.BreakMinutes, hasWorked ? r.WorkedMinutes : null, r.Status, r.IsCorrected, r.Exceeded, r.IsLate));
        }

        // Days with no record are worked out from the calendar, so "who was absent" is answered too.
        if (!query.LateOnly && query.Status is null or AttendanceStatus.Absent or AttendanceStatus.OnLeave)
        {
            var days = await DayContext.LoadAsync(db, from, to, ids, ct);
            var recorded = records.Select(r => (r.EmployeeId, r.WorkDate)).ToHashSet();
            foreach (var e in employees.Where(e => e.IsActive))
            {
                for (var date = from > e.DateOfJoining ? from : e.DateOfJoining; date <= to; date = date.AddDays(1))
                {
                    if (recorded.Contains((e.Id, date)))
                        continue;
                    var facts = days.For(e.Id, date);
                    AttendanceStatus? status = facts.NonWorkingDay ? null
                        : facts.FullDayLeave || facts.HalfDayLeave ? AttendanceStatus.OnLeave
                        : date < today ? AttendanceStatus.Absent
                        : null;
                    if (status is not null)
                        rows.Add(new AttendanceReportRowDto(null, e.Id, e.EmployeeCode, e.FullName, date, null, null, null, null, status.Value, false, false));
                }
            }
        }

        return rows.Where(r => query.Status is null || r.Status == query.Status)
            .Where(r => !query.LateOnly || r.IsLate)
            .OrderByDescending(r => r.Date).ThenBy(r => r.EmployeeName).ThenBy(r => r.EmployeeId).ToList();
    }

    public async Task<LateSummaryDto> GetLateSummaryAsync(string? month, CancellationToken ct = default)
    {
        var (first, last) = ParseMonth(month, Today);
        var settings = await settingsProvider.GetAsync(ct);

        // Weekend and holiday work (Extra Day) is not a working day, so it neither counts as a day worked nor can be late.
        var rows = await (from r in db.AttendanceRecords.AsNoTracking()
                          join e in db.Employees on r.EmployeeId equals e.Id
                          join d in db.Departments on e.DepartmentId equals d.Id
                          where r.WorkDate >= first && r.WorkDate <= last && r.Status != AttendanceStatus.ExtraDay
                          group r by new { e.Id, e.EmployeeCode, e.FirstName, e.LastName, Department = d.Name } into g
                          select new { g.Key.Id, g.Key.EmployeeCode, g.Key.FirstName, g.Key.LastName, g.Key.Department, DaysWorked = g.Count(), LateDays = g.Count(x => x.IsLate) })
            .ToListAsync(ct);

        var ordered = rows.OrderByDescending(r => r.LateDays).ThenBy(r => r.FirstName).ThenBy(r => r.LastName)
            .Select(r => new LateSummaryRowDto(r.Id, r.EmployeeCode, $"{r.FirstName} {r.LastName}", r.Department, r.DaysWorked, r.LateDays)).ToList();
        return new LateSummaryDto($"{first:yyyy-MM}", settings.LateAfterMinutes, ordered);
    }

    public async Task<AttendanceDetailDto> GetDetailAsync(int recordId, CancellationToken ct = default)
    {
        var record = await db.AttendanceRecords.AsNoTracking().Include(r => r.Breaks).Include(r => r.Employee)
            .SingleOrDefaultAsync(r => r.Id == recordId, ct) ?? throw new NotFoundException("Attendance record not found.");

        var history = await (
            from c in db.AttendanceCorrections.AsNoTracking()
            join e in db.Employees on c.CorrectedByEmployeeId equals e.Id
            where c.AttendanceRecordId == recordId
            orderby c.CorrectedAtUtc descending
            select new { Correction = c, e.FirstName, e.LastName }).ToListAsync(ct);

        var now = Now;
        var settings = await settingsProvider.GetAsync(ct);
        return new AttendanceDetailDto(
            record.Id, record.EmployeeId, record.Employee!.EmployeeCode, record.Employee.FullName, record.WorkDate,
            record.CheckInUtc, record.CheckOutUtc, record.WorkedMinutes, record.BreakMinutes, record.Status, record.IsCorrected,
            record.Breaks.OrderBy(b => b.StartUtc).Select(b => ToBreakDto(b, now, settings)).ToList(),
            history.Select(h => new CorrectionDto(h.Correction.Id, $"{h.FirstName} {h.LastName}", h.Correction.CorrectedAtUtc,
                h.Correction.Reason, ParseJson(h.Correction.OldValues), ParseJson(h.Correction.NewValues))).ToList());
    }

    private static AttendanceDayDto ToDayRow(AttendanceRecord r, DateTime now)
    {
        var open = r.Status == AttendanceStatus.InProgress;
        var running = r.Breaks.FirstOrDefault(b => b.EndUtc is null);
        var completed = r.Breaks.Where(b => b.EndUtc is not null).Sum(b => b.Minutes);
        var breaks = open ? completed + (running is null ? 0 : WorkTimeCalculator.MinutesBetween(running.StartUtc, now)) : r.BreakMinutes;
        int? worked = open ? WorkTimeCalculator.LiveWorkedMinutes(r.CheckInUtc, now, completed, running?.StartUtc)
            : r.Status == AttendanceStatus.MissedCheckout ? null
            : r.WorkedMinutes;
        return new AttendanceDayDto(r.WorkDate, r.Id, r.CheckInUtc, r.CheckOutUtc, breaks, worked, r.Status, r.IsCorrected, r.Breaks.Any(b => b.ExceededLimit), r.IsLate);
    }

    private static (DateOnly First, DateOnly Last) ParseMonth(string? month, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(month))
            return (new DateOnly(today.Year, today.Month, 1), new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month)));

        var match = MonthPattern.Match(month.Trim());
        if (!match.Success || int.Parse(match.Groups["y"].Value) is < 2000 or > 2100)
            throw new ValidationAppException("month", "Use the format yyyy-MM, for example 2026-11.");

        var year = int.Parse(match.Groups["y"].Value);
        var m = int.Parse(match.Groups["m"].Value);
        return (new DateOnly(year, m, 1), new DateOnly(year, m, DateTime.DaysInMonth(year, m)));
    }

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
