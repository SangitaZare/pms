namespace Pms.Domain.Rules;

public static class LeaveDayCalculator
{
    /// <summary>
    /// Working days in [from, to] skipping Saturdays, Sundays and company holidays.
    /// A half day counts 0.5 and is only valid when from == to on a working day.
    /// </summary>
    public static decimal CountWorkingDays(DateOnly from, DateOnly to, IReadOnlySet<DateOnly> holidays, bool isHalfDay = false)
    {
        if (to < from) return 0;
        if (isHalfDay)
            return from == to && IsWorkingDay(from, holidays) ? 0.5m : 0;

        decimal days = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
            if (IsWorkingDay(d, holidays)) days++;
        return days;
    }

    public static bool IsWorkingDay(DateOnly date, IReadOnlySet<DateOnly> holidays) =>
        date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !holidays.Contains(date);

    /// <summary>Expands holiday date ranges into individual dates.</summary>
    public static HashSet<DateOnly> ExpandHolidays(IEnumerable<(DateOnly Start, DateOnly End)> ranges)
    {
        var set = new HashSet<DateOnly>();
        foreach (var (start, end) in ranges)
            for (var d = start; d <= end; d = d.AddDays(1)) set.Add(d);
        return set;
    }

    /// <summary>Available = Quota - Approved - Pending. A null quota (Unpaid) means unlimited.</summary>
    public static decimal? Available(decimal? quota, decimal approved, decimal pending) =>
        quota is null ? null : quota.Value - approved - pending;
}
