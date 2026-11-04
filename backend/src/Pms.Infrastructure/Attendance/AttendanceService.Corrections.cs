using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Infrastructure.Attendance;

public partial class AttendanceService
{
    private static readonly JsonSerializerOptions SnapshotJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<AttendanceDetailDto> CorrectAsync(int recordId, CorrectAttendanceRequest request, CancellationToken ct = default)
    {
        var employeeId = await db.AttendanceRecords.AsNoTracking().Where(r => r.Id == recordId).Select(r => (int?)r.EmployeeId).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Attendance record not found.");
        if (employeeId == caller.EmployeeId)
            throw new ForbiddenException("You cannot correct your own attendance. Ask another HR or Admin.");

        // A day that should already have closed becomes Missed Checkout first, so it can be corrected like any other.
        await CloseStaleAsync(employeeId, ct);

        var record = await db.AttendanceRecords.Include(r => r.Breaks).Include(r => r.Employee)
            .SingleOrDefaultAsync(r => r.Id == recordId, ct) ?? throw new NotFoundException("Attendance record not found.");
        if (record.Status == AttendanceStatus.InProgress)
            throw new BusinessRuleException("Today's attendance is still running. Correct it after the employee checks out.", "day_in_progress");

        var checkIn = request.CheckIn.UtcDateTime;
        var checkOut = request.CheckOut.UtcDateTime;
        if (IstTime.ToIstDate(checkIn) != record.WorkDate)
            throw new ValidationAppException("checkIn", $"Check-in must be on {DisplayText.Date(record.WorkDate)}.");

        var settings = await settingsProvider.GetAsync(ct);
        var facts = (await DayContext.LoadAsync(db, record.WorkDate, record.WorkDate, [record.EmployeeId], ct)).For(record.EmployeeId, record.WorkDate);

        var breaks = (request.Breaks ?? []).Select(b => (b.Type, b.Start.UtcDateTime, b.End.UtcDateTime));
        var change = ApplyCorrection(record, checkIn, checkOut, breaks, request.Reason.Trim(), settings, facts);
        if (change is null)
        {
            db.ChangeTracker.Clear(); // nothing to save; leave the stored day exactly as it was
            throw new BusinessRuleException("Nothing was changed.", "no_changes");
        }

        notifier.Add(record.EmployeeId, NotificationType.AttendanceCorrected, "Attendance corrected",
            DescribeChange(record.WorkDate, change.Value.CheckInChanged, change.Value.CheckOutChanged, change.Value.BreaksChanged, checkIn, checkOut),
            "/attendance");

        await SaveAsync(ct);
        log.LogInformation("Attendance {RecordId} for employee {EmployeeId} corrected by {CallerEmployeeId}", recordId, record.EmployeeId, caller.EmployeeId);
        return await GetDetailAsync(recordId, ct);
    }

    private readonly record struct CorrectionChange(bool CheckInChanged, bool CheckOutChanged, bool BreaksChanged);

    /// <summary>
    /// Replaces the day's times and breaks, works out the minutes and status again, marks the day corrected and adds the audit row.
    /// Nothing is saved here. Returns null when the day would not change; the caller must then throw the tracked changes away.
    /// Used by HR correcting a day directly and by approving an employee's request, so both behave the same.
    /// </summary>
    private CorrectionChange? ApplyCorrection(AttendanceRecord record, DateTime checkIn, DateTime checkOut,
        IEnumerable<(BreakType Type, DateTime Start, DateTime End)> breaks, string reason, WorkSettings settings, DayContext.Facts facts)
    {
        var oldSnapshot = Snapshot(record);
        var oldCheckIn = record.CheckInUtc;
        var oldCheckOut = record.CheckOutUtc;
        var oldBreaks = BreaksKey(record.Breaks);

        // Replace the day's times and breaks, then recompute minutes and status from them.
        db.AttendanceBreaks.RemoveRange(record.Breaks.ToList());
        record.Breaks.Clear();
        foreach (var b in breaks.OrderBy(b => b.Start))
        {
            var minutes = WorkTimeCalculator.MinutesBetween(b.Start, b.End);
            record.Breaks.Add(new AttendanceBreak
            {
                BreakType = b.Type,
                StartUtc = b.Start,
                EndUtc = b.End,
                Minutes = minutes,
                ExceededLimit = WorkTimeCalculator.ExceedsBreakLimit(b.Type, minutes, settings)
            });
        }

        record.CheckInUtc = checkIn;
        record.CheckOutUtc = checkOut;
        record.BreakMinutes = record.Breaks.Sum(b => b.Minutes);
        record.WorkedMinutes = WorkTimeCalculator.WorkedMinutes(checkIn, checkOut, record.BreakMinutes);
        record.Status = DayStatusCalculator.ForWorkedDay(facts.NonWorkingDay, record.WorkedMinutes, settings, facts.HalfDayLeave);

        var newSnapshot = Snapshot(record);
        if (newSnapshot == oldSnapshot)
            return null;

        record.IsCorrected = true;
        record.IsLate = LateMarkCalculator.IsLate(checkIn, settings.LateAfterMinutes, facts.NonWorkingDay, facts.FullDayLeave, facts.FirstHalfLeave);
        record.UpdatedAtUtc = Now;
        db.AttendanceCorrections.Add(new AttendanceCorrection
        {
            AttendanceRecordId = record.Id,
            CorrectedByEmployeeId = caller.EmployeeId,
            OldValues = oldSnapshot,
            NewValues = newSnapshot,
            Reason = reason,
            CorrectedAtUtc = Now
        });

        return new CorrectionChange(oldCheckIn != checkIn, oldCheckOut != checkOut, oldBreaks != BreaksKey(record.Breaks));
    }

    /// <summary>One specific change reads as the spec's example ("Your check-out on 3 Nov was corrected to 6:30 PM"); several read generally.</summary>
    private static string DescribeChange(DateOnly date, bool checkInChanged, bool checkOutChanged, bool breaksChanged, DateTime checkIn, DateTime checkOut)
    {
        var day = DisplayText.Date(date);
        return (checkInChanged, checkOutChanged, breaksChanged) switch
        {
            (true, false, false) => $"Your check-in on {day} was corrected to {DisplayText.TimeIst(checkIn)}",
            (false, true, false) => $"Your check-out on {day} was corrected to {DisplayText.TimeIst(checkOut)}",
            (false, false, true) => $"Your breaks on {day} were corrected",
            _ => $"Your attendance on {day} was corrected by HR"
        };
    }

    private static string BreaksKey(IEnumerable<AttendanceBreak> breaks) =>
        string.Join("|", breaks.OrderBy(b => b.StartUtc).Select(b => $"{b.BreakType}:{b.StartUtc:O}:{b.EndUtc:O}"));

    /// <summary>The values HR can change, as JSON, kept before and after for the audit trail.</summary>
    private static string Snapshot(AttendanceRecord r) => JsonSerializer.Serialize(new
    {
        checkInUtc = r.CheckInUtc,
        checkOutUtc = r.CheckOutUtc,
        status = r.Status,
        workedMinutes = r.WorkedMinutes,
        breakMinutes = r.BreakMinutes,
        breaks = r.Breaks.OrderBy(b => b.StartUtc).Select(b => new { type = b.BreakType, startUtc = b.StartUtc, endUtc = b.EndUtc, minutes = b.Minutes })
    }, SnapshotJson);
}
