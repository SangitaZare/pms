using Pms.Domain.Enums;

namespace Pms.Domain.Rules;

public static class WorkTimeCalculator
{
    /// <summary>Whole minutes between two instants, never negative.</summary>
    public static int MinutesBetween(DateTime fromUtc, DateTime toUtc) =>
        toUtc <= fromUtc ? 0 : (int)Math.Floor((toUtc - fromUtc).TotalMinutes);

    /// <summary>Worked time = (check out - check in) - total break time, never negative.</summary>
    public static int WorkedMinutes(DateTime checkInUtc, DateTime checkOutUtc, int breakMinutes) =>
        Math.Max(0, MinutesBetween(checkInUtc, checkOutUtc) - breakMinutes);

    /// <summary>Live worked minutes while the day is open; a running break does not count.</summary>
    public static int LiveWorkedMinutes(DateTime checkInUtc, DateTime nowUtc, int completedBreakMinutes, DateTime? runningBreakStartUtc)
    {
        // Subtract first, floor once: flooring each part separately can be off by a minute.
        var runningBreak = runningBreakStartUtc is null ? TimeSpan.Zero : nowUtc - runningBreakStartUtc.Value;
        var worked = (nowUtc - checkInUtc) - runningBreak - TimeSpan.FromMinutes(completedBreakMinutes);
        return worked <= TimeSpan.Zero ? 0 : (int)Math.Floor(worked.TotalMinutes);
    }

    /// <summary>The instant the employee reaches the required minutes if they keep working from now.</summary>
    public static DateTime ExpectedLeaveTimeUtc(DateTime nowUtc, int workedMinutes, int requiredMinutes) =>
        nowUtc.AddMinutes(Math.Max(0, requiredMinutes - workedMinutes));

    public static int BreakLimitMinutes(BreakType type, WorkSettings settings) => type switch
    {
        BreakType.Lunch => settings.LunchLimitMinutes,
        BreakType.Tea => settings.TeaLimitMinutes,
        _ => int.MaxValue
    };

    /// <summary>Lunch and Tea are limited per break; Personal has no limit. Over the limit is flagged, never blocked.</summary>
    public static bool ExceedsBreakLimit(BreakType type, int minutes, WorkSettings settings) =>
        minutes > BreakLimitMinutes(type, settings);
}
