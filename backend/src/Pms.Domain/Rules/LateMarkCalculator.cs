namespace Pms.Domain.Rules;

/// <summary>
/// Whether a check-in is a late arrival. Late means after the cut-off time of day (IST), compared to the minute:
/// with the default 9:45 AM, 9:45 (any seconds) is on time and 9:46 is late.
/// </summary>
public static class LateMarkCalculator
{
    /// <summary>9:45 AM, in minutes after midnight (IST).</summary>
    public const int DefaultLateAfterMinutes = 585;

    /// <summary>A cut-off at midnight means late marks are off: nobody can check in after it.</summary>
    public const int Off = 1440;

    /// <summary>
    /// Not late on a weekend or holiday (that is an Extra Day), on a full day of approved leave, or on a day with first-half leave,
    /// where arriving after lunch is expected.
    /// </summary>
    public static bool IsLate(DateTime checkInUtc, int lateAfterMinutes, bool nonWorkingDay, bool onFullDayLeave, bool onFirstHalfLeave)
    {
        if (lateAfterMinutes >= Off || nonWorkingDay || onFullDayLeave || onFirstHalfLeave)
            return false;

        var ist = IstTime.ToIst(checkInUtc);
        return ist.Hour * 60 + ist.Minute > lateAfterMinutes;
    }
}
