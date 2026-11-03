using Pms.Domain.Rules;

namespace Pms.Tests.Domain;

public class LeaveDayCalculatorTests
{
    // November 2026: 6 = Friday, 7 = Saturday, 8 = Sunday, 9 = Monday
    private static DateOnly D(int day) => new(2026, 11, day);
    private static readonly IReadOnlySet<DateOnly> NoHolidays = new HashSet<DateOnly>();

    [Fact]
    public void Spec_example_friday_to_monday_is_2_days()
    {
        Assert.Equal(2m, LeaveDayCalculator.CountWorkingDays(D(6), D(9), NoHolidays));
    }

    [Fact]
    public void Single_working_day_is_1()
    {
        Assert.Equal(1m, LeaveDayCalculator.CountWorkingDays(D(10), D(10), NoHolidays));
    }

    [Fact]
    public void Weekend_only_range_is_0_so_it_can_be_rejected()
    {
        Assert.Equal(0m, LeaveDayCalculator.CountWorkingDays(D(7), D(8), NoHolidays));
    }

    [Fact]
    public void Full_week_is_5_days()
    {
        Assert.Equal(5m, LeaveDayCalculator.CountWorkingDays(D(2), D(8), NoHolidays));
    }

    [Fact]
    public void Company_holidays_are_skipped()
    {
        var holidays = new HashSet<DateOnly> { D(10) };
        Assert.Equal(2m, LeaveDayCalculator.CountWorkingDays(D(9), D(11), holidays));
    }

    [Fact]
    public void Range_made_only_of_holidays_and_weekend_is_0()
    {
        var holidays = new HashSet<DateOnly> { D(6) };
        Assert.Equal(0m, LeaveDayCalculator.CountWorkingDays(D(6), D(8), holidays));
    }

    [Fact]
    public void To_date_before_from_date_is_0()
    {
        Assert.Equal(0m, LeaveDayCalculator.CountWorkingDays(D(10), D(9), NoHolidays));
    }

    [Fact]
    public void Half_day_on_a_working_day_is_half()
    {
        Assert.Equal(0.5m, LeaveDayCalculator.CountWorkingDays(D(10), D(10), NoHolidays, isHalfDay: true));
    }

    [Fact]
    public void Half_day_with_different_from_and_to_is_not_valid()
    {
        Assert.Equal(0m, LeaveDayCalculator.CountWorkingDays(D(10), D(11), NoHolidays, isHalfDay: true));
    }

    [Fact]
    public void Half_day_on_a_weekend_or_holiday_is_not_valid()
    {
        Assert.Equal(0m, LeaveDayCalculator.CountWorkingDays(D(7), D(7), NoHolidays, isHalfDay: true));
        Assert.Equal(0m, LeaveDayCalculator.CountWorkingDays(D(10), D(10), new HashSet<DateOnly> { D(10) }, isHalfDay: true));
    }

    [Fact]
    public void Holiday_ranges_expand_to_every_date_inclusive()
    {
        var set = LeaveDayCalculator.ExpandHolidays([(D(10), D(12)), (D(20), D(20))]);
        Assert.Equal(4, set.Count);
        Assert.Contains(D(11), set);
        Assert.Contains(D(20), set);
    }

    [Fact]
    public void Available_is_quota_minus_approved_minus_pending()
    {
        Assert.Equal(8m, LeaveDayCalculator.Available(12m, approved: 2m, pending: 2m));
        Assert.Equal(11.5m, LeaveDayCalculator.Available(12m, 0m, 0.5m));
    }

    [Fact]
    public void Unpaid_leave_has_no_limit()
    {
        Assert.Null(LeaveDayCalculator.Available(null, 30m, 5m));
    }
}
