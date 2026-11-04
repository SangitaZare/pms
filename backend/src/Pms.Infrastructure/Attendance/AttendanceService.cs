using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Attendance;

/// <summary>
/// The employee's own day: check in, breaks, check out. Times come from the server clock, so closing the browser
/// or refreshing never loses time. Queries and HR corrections live in the other partial files.
/// </summary>
public partial class AttendanceService(
    PmsDbContext db,
    ICurrentUser caller,
    IWorkSettingsProvider settingsProvider,
    INotificationPublisher notifier,
    TimeProvider clock,
    ILogger<AttendanceService> log) : IAttendanceService, IMissedCheckoutProcessor, ICorrectionRequestService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => IstTime.ToIstDate(Now);

    public async Task<TodayAttendanceDto> GetTodayAsync(CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        await CloseStaleAsync(employee.Id, ct);
        return await BuildTodayAsync(employee.Id, await LoadRecordAsync(employee.Id, Today, ct), ct);
    }

    public async Task<TodayAttendanceDto> CheckInAsync(CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        await CloseStaleAsync(employee.Id, ct);

        var now = Now;
        var today = Today;
        if (today < employee.DateOfJoining)
            throw new BusinessRuleException($"You can start checking in from your joining date, {DisplayText.Date(employee.DateOfJoining)}.", "before_joining");
        if (now >= AttendanceCutoff.Utc(today))
            throw new BusinessRuleException("Check-in is closed for today after 11:59 PM.", "checkin_closed");
        if (await db.AttendanceRecords.AnyAsync(r => r.EmployeeId == employee.Id && r.WorkDate == today, ct))
            throw new BusinessRuleException("You have already checked in today. Ask HR to correct your record if needed.", "already_checked_in");

        // The late mark is decided now, with today's setting and calendar, and kept (changing the setting later does not rewrite it).
        var settings = await settingsProvider.GetAsync(ct);
        var facts = (await DayContext.LoadAsync(db, today, today, [employee.Id], ct)).For(employee.Id, today);
        var late = LateMarkCalculator.IsLate(now, settings.LateAfterMinutes, facts.NonWorkingDay, facts.FullDayLeave, facts.FirstHalfLeave);

        var record = new AttendanceRecord { EmployeeId = employee.Id, WorkDate = today, CheckInUtc = now, Status = AttendanceStatus.InProgress, IsLate = late };
        db.AttendanceRecords.Add(record);
        await SaveAsync(ct);

        log.LogInformation("Employee {EmployeeId} checked in on {Date}", employee.Id, today);
        return await BuildTodayAsync(employee.Id, record, ct);
    }

    public async Task<TodayAttendanceDto> StartBreakAsync(BreakType type, CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        var record = await OpenRecordAsync(employee.Id, ct);
        if (record.Breaks.Any(b => b.EndUtc is null))
            throw new BusinessRuleException("A break is already running. End it first.", "break_running");

        var now = Now;
        record.Breaks.Add(new AttendanceBreak { BreakType = type, StartUtc = now });
        record.UpdatedAtUtc = now; // touches the day's row so its version check also guards the new break
        await SaveAsync(ct);

        return await BuildTodayAsync(employee.Id, record, ct);
    }

    public async Task<TodayAttendanceDto> EndBreakAsync(CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        var record = await OpenRecordAsync(employee.Id, ct);
        var running = record.Breaks.FirstOrDefault(b => b.EndUtc is null)
            ?? throw new BusinessRuleException("There is no running break to end.", "no_running_break");

        var now = Now;
        EndBreak(running, now, await settingsProvider.GetAsync(ct));
        record.BreakMinutes = record.Breaks.Sum(b => b.Minutes);
        record.UpdatedAtUtc = now;
        await SaveAsync(ct);

        return await BuildTodayAsync(employee.Id, record, ct);
    }

    public async Task<TodayAttendanceDto> CheckOutAsync(bool confirmShortDay, CancellationToken ct = default)
    {
        var employee = await RequireActiveEmployeeAsync(ct);
        var record = await OpenRecordAsync(employee.Id, ct);
        var settings = await settingsProvider.GetAsync(ct);
        var now = Now;
        var facts = (await DayContext.LoadAsync(db, record.WorkDate, record.WorkDate, [employee.Id], ct)).For(employee.Id, record.WorkDate);

        // Work it out first without touching anything, so a "please confirm" answer leaves the day exactly as it was.
        var running = record.Breaks.FirstOrDefault(b => b.EndUtc is null);
        var breakMinutes = record.Breaks.Where(b => b.EndUtc is not null).Sum(b => b.Minutes)
            + (running is null ? 0 : WorkTimeCalculator.MinutesBetween(running.StartUtc, now));
        var worked = WorkTimeCalculator.WorkedMinutes(record.CheckInUtc, now, breakMinutes);
        var status = DayStatusCalculator.ForWorkedDay(facts.NonWorkingDay, worked, settings, facts.HalfDayLeave);

        if (!confirmShortDay && status is AttendanceStatus.ShortDay or AttendanceStatus.HalfDay or AttendanceStatus.Absent)
        {
            throw new ConfirmationRequiredException(
                $"You have worked {DisplayText.Duration(worked)}. Today will be marked {DisplayText.StatusLabel(status)}. Check out anyway?",
                new Dictionary<string, object?>
                {
                    ["workedMinutes"] = worked,
                    ["projectedStatus"] = status.ToString()
                });
        }

        if (running is not null)
            EndBreak(running, now, settings); // checking out during a break ends the break first
        record.BreakMinutes = record.Breaks.Sum(b => b.Minutes);
        record.WorkedMinutes = worked;
        record.CheckOutUtc = now;
        record.Status = status;
        record.UpdatedAtUtc = now;
        await SaveAsync(ct);

        log.LogInformation("Employee {EmployeeId} checked out on {Date} with {Worked} worked, {Status}", employee.Id, record.WorkDate, DisplayText.Duration(worked), status);
        return await BuildTodayAsync(employee.Id, record, ct);
    }

    /// <summary>Called by the background job for everyone, and lazily for one employee on each of their actions.</summary>
    public Task<int> CloseStaleDaysAsync(CancellationToken ct = default) => CloseStaleAsync(null, ct);

    private async Task<int> CloseStaleAsync(int? employeeId, CancellationToken ct)
    {
        var now = Now;
        var today = Today;

        var candidates = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Status == AttendanceStatus.InProgress && r.WorkDate <= today && (employeeId == null || r.EmployeeId == employeeId))
            .Select(r => new { r.Id, r.WorkDate })
            .ToListAsync(ct);
        var due = candidates.Where(c => AttendanceCutoff.Utc(c.WorkDate) <= now).Select(c => c.Id).ToList();
        if (due.Count == 0)
            return 0;

        var settings = await settingsProvider.GetAsync(ct);
        var closed = 0;
        foreach (var id in due)
        {
            var record = await db.AttendanceRecords.Include(r => r.Breaks).Include(r => r.Employee)
                .SingleOrDefaultAsync(r => r.Id == id, ct);
            if (record is null || record.Status != AttendanceStatus.InProgress)
                continue; // closed by someone else in the meantime

            var cutoff = AttendanceCutoff.Utc(record.WorkDate);
            var running = record.Breaks.FirstOrDefault(b => b.EndUtc is null);
            if (running is not null)
                EndBreak(running, running.StartUtc < cutoff ? cutoff : running.StartUtc, settings);

            // No check-out time is known, so worked time stays empty until HR corrects the day.
            record.BreakMinutes = record.Breaks.Sum(b => b.Minutes);
            record.WorkedMinutes = 0;
            record.Status = AttendanceStatus.MissedCheckout;
            record.UpdatedAtUtc = now;

            var date = DisplayText.Date(record.WorkDate);
            notifier.Add(record.EmployeeId, NotificationType.MissedCheckout, "Missed checkout", $"You did not check out on {date}", "/attendance");
            await notifier.AddForHrAsync(NotificationType.MissedCheckout, "Missed checkout",
                $"{record.Employee!.FullName} did not check out on {date}", "/hr/attendance", exceptEmployeeId: record.EmployeeId, ct: ct);

            try
            {
                await db.SaveChangesAsync(ct);
                closed++;
                log.LogInformation("Closed {Date} for employee {EmployeeId} as Missed Checkout", record.WorkDate, record.EmployeeId);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear(); // the employee acted at the same instant; they win, and nothing is left half-done
            }
        }

        return closed;
    }

    // ---- helpers shared by the partial files ----

    private async Task<Employee> RequireActiveEmployeeAsync(CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking().SingleOrDefaultAsync(e => e.Id == caller.EmployeeId, ct);
        return employee is { IsActive: true }
            ? employee
            : throw new ForbiddenException("Your account is inactive. Please contact HR.", "account_inactive");
    }

    private Task<AttendanceRecord?> LoadRecordAsync(int employeeId, DateOnly date, CancellationToken ct) =>
        db.AttendanceRecords.Include(r => r.Breaks).SingleOrDefaultAsync(r => r.EmployeeId == employeeId && r.WorkDate == date, ct);

    /// <summary>Today's record, but only if the day is still open; otherwise explains why the action is not possible.</summary>
    private async Task<AttendanceRecord> OpenRecordAsync(int employeeId, CancellationToken ct)
    {
        await CloseStaleAsync(employeeId, ct);
        var record = await LoadRecordAsync(employeeId, Today, ct)
            ?? throw new BusinessRuleException("You have not checked in today. Check in first.", "not_checked_in");

        if (record.Status == AttendanceStatus.MissedCheckout)
            throw new BusinessRuleException("Today was closed at 11:59 PM as Missed Checkout. Ask HR to correct it.", "day_closed");
        if (record.CheckOutUtc is not null)
            throw new BusinessRuleException("You have already checked out today.", "already_checked_out");
        return record;
    }

    private static void EndBreak(AttendanceBreak b, DateTime endUtc, WorkSettings settings)
    {
        b.EndUtc = endUtc;
        b.Minutes = WorkTimeCalculator.MinutesBetween(b.StartUtc, endUtc);
        b.ExceededLimit = WorkTimeCalculator.ExceedsBreakLimit(b.BreakType, b.Minutes, settings);
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("Your attendance was just updated somewhere else. Please refresh and try again.");
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, "IX_AttendanceBreaks_AttendanceRecordId"))
        {
            db.ChangeTracker.Clear();
            throw new BusinessRuleException("A break is already running. End it first.", "break_running");
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, "IX_AttendanceRecords_EmployeeId_WorkDate"))
        {
            db.ChangeTracker.Clear();
            throw new BusinessRuleException("You have already checked in today. Ask HR to correct your record if needed.", "already_checked_in");
        }
    }

    private static BreakDto ToBreakDto(AttendanceBreak b, DateTime now, WorkSettings settings)
    {
        var running = b.EndUtc is null;
        var minutes = running ? WorkTimeCalculator.MinutesBetween(b.StartUtc, now) : b.Minutes;
        var limit = WorkTimeCalculator.BreakLimitMinutes(b.BreakType, settings);
        return new BreakDto(b.Id, b.BreakType, b.StartUtc, b.EndUtc, minutes, limit == int.MaxValue ? null : limit,
            running ? WorkTimeCalculator.ExceedsBreakLimit(b.BreakType, minutes, settings) : b.ExceededLimit, running);
    }

    private async Task<TodayAttendanceDto> BuildTodayAsync(int employeeId, AttendanceRecord? record, CancellationToken ct)
    {
        var now = Now;
        var today = Today;
        var settings = await settingsProvider.GetAsync(ct);
        var facts = (await DayContext.LoadAsync(db, today, today, [employeeId], ct)).For(employeeId, today);

        // Half-day leave halves every threshold, so the day's target is half too.
        var required = (int)Math.Ceiling(settings.RequiredWorkMinutes * (facts.HalfDayLeave ? 0.5 : 1.0));

        if (record is null)
        {
            return new TodayAttendanceDto(today, now, DayState.NotCheckedIn, null, facts.NonWorkingDay, facts.FullDayLeave, facts.HalfDayLeave,
                null, null, null, 0, 0, 0, required, required, null, null, []);
        }

        var breaks = record.Breaks.OrderBy(b => b.StartUtc).Select(b => ToBreakDto(b, now, settings)).ToList();
        var running = record.Breaks.FirstOrDefault(b => b.EndUtc is null);
        var open = record.Status == AttendanceStatus.InProgress;

        var state = record.Status == AttendanceStatus.MissedCheckout ? DayState.MissedCheckout
            : !open ? DayState.CheckedOut
            : running is not null ? DayState.OnBreak
            : DayState.Working;

        var completedBreakMinutes = record.Breaks.Where(b => b.EndUtc is not null).Sum(b => b.Minutes);
        var breakMinutes = completedBreakMinutes + (running is null ? 0 : WorkTimeCalculator.MinutesBetween(running.StartUtc, now));

        int workedMinutes, workedSeconds;
        if (open)
        {
            workedMinutes = WorkTimeCalculator.LiveWorkedMinutes(record.CheckInUtc, now, completedBreakMinutes, running?.StartUtc);
            var breakSeconds = record.Breaks.Where(b => b.EndUtc is not null).Sum(b => (b.EndUtc!.Value - b.StartUtc).TotalSeconds)
                + (running is null ? 0 : (now - running.StartUtc).TotalSeconds);
            workedSeconds = (int)Math.Max(0, Math.Floor((now - record.CheckInUtc).TotalSeconds - breakSeconds));
        }
        else
        {
            workedMinutes = record.WorkedMinutes;
            workedSeconds = record.WorkedMinutes * 60;
        }

        var remaining = Math.Max(0, required - workedMinutes);
        DateTime? expectedLeave = open ? WorkTimeCalculator.ExpectedLeaveTimeUtc(now, workedMinutes, required) : null;
        AttendanceStatus? projected = open ? DayStatusCalculator.ForWorkedDay(facts.NonWorkingDay, workedMinutes, settings, facts.HalfDayLeave) : null;

        return new TodayAttendanceDto(today, now, state, record.Status, facts.NonWorkingDay, facts.FullDayLeave, facts.HalfDayLeave,
            record.Id, record.CheckInUtc, record.CheckOutUtc, workedSeconds, workedMinutes, breakMinutes, required, remaining,
            expectedLeave, projected, breaks, record.IsLate);
    }
}
