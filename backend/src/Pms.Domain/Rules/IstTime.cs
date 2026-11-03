namespace Pms.Domain.Rules;

/// <summary>
/// Everything is stored in UTC and shown in IST. India has no daylight saving, so a fixed
/// +05:30 offset is exact and avoids platform differences in time zone ids.
/// </summary>
public static class IstTime
{
    public static readonly TimeSpan Offset = new(5, 30, 0);

    public static DateTime ToIst(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Unspecified) + Offset;

    /// <summary>The IST calendar date of an instant. Used as AttendanceRecord.WorkDate.</summary>
    public static DateOnly ToIstDate(DateTime utc) => DateOnly.FromDateTime(ToIst(utc));

    /// <summary>The UTC instant of a wall-clock time in IST, e.g. 11:59 PM cut-off for a date.</summary>
    public static DateTime ToUtc(DateOnly istDate, TimeOnly istTime) =>
        DateTime.SpecifyKind(istDate.ToDateTime(istTime) - Offset, DateTimeKind.Utc);
}
