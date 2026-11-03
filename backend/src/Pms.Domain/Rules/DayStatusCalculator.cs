using Pms.Domain.Enums;

namespace Pms.Domain.Rules;

public static class DayStatusCalculator
{
    /// <summary>
    /// Status of a closed working day from worked minutes.
    /// With a half-day leave the thresholds halve (half-day leave + 4h work = Full Day).
    /// </summary>
    public static AttendanceStatus ForWorkedMinutes(int workedMinutes, WorkSettings settings, bool hasHalfDayLeave = false)
    {
        var scale = hasHalfDayLeave ? 0.5 : 1.0;
        if (workedMinutes >= settings.RequiredWorkMinutes * scale) return AttendanceStatus.FullDay;
        if (workedMinutes >= settings.ShortDayMinutes * scale) return AttendanceStatus.ShortDay;
        if (workedMinutes >= settings.HalfDayMinutes * scale) return AttendanceStatus.HalfDay;
        return AttendanceStatus.Absent;
    }

    /// <summary>Status for a day with no check-in.</summary>
    public static AttendanceStatus ForDayWithoutWork(bool isWeekendOrHoliday, bool hasApprovedFullDayLeave) =>
        hasApprovedFullDayLeave ? AttendanceStatus.OnLeave
        : isWeekendOrHoliday ? AttendanceStatus.HolidayWeekend
        : AttendanceStatus.Absent;

    /// <summary>Work on a weekend or holiday is recorded as Extra Day, with no penalty.</summary>
    public static AttendanceStatus ForWorkedDay(bool isWeekendOrHoliday, int workedMinutes, WorkSettings settings, bool hasHalfDayLeave = false) =>
        isWeekendOrHoliday ? AttendanceStatus.ExtraDay : ForWorkedMinutes(workedMinutes, settings, hasHalfDayLeave);

    public static bool IsWeekend(DateOnly date) =>
        date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
