using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Tests.Domain;

public class WorkTimeCalculatorTests
{
    private static DateTime Utc(int h, int m, int s = 0) => new(2026, 11, 3, h, m, s, DateTimeKind.Utc);

    [Fact]
    public void Spec_example_9_30_to_6_30_with_one_hour_of_breaks_is_8h()
    {
        // 9:30 AM IST = 04:00 UTC, 6:30 PM IST = 13:00 UTC
        Assert.Equal(480, WorkTimeCalculator.WorkedMinutes(Utc(4, 0), Utc(13, 0), breakMinutes: 60));
    }

    [Fact]
    public void Checkout_before_checkin_gives_zero()
    {
        Assert.Equal(0, WorkTimeCalculator.WorkedMinutes(Utc(10, 0), Utc(9, 0), 0));
    }

    [Fact]
    public void Breaks_longer_than_the_day_never_give_negative_time()
    {
        Assert.Equal(0, WorkTimeCalculator.WorkedMinutes(Utc(4, 0), Utc(5, 0), breakMinutes: 90));
    }

    [Fact]
    public void Partial_minutes_are_floored()
    {
        Assert.Equal(59, WorkTimeCalculator.MinutesBetween(Utc(4, 0), Utc(4, 59, 59)));
    }

    [Fact]
    public void Live_time_excludes_completed_breaks()
    {
        // in at 04:00, now 08:00 (4h), 45 min lunch done
        Assert.Equal(195, WorkTimeCalculator.LiveWorkedMinutes(Utc(4, 0), Utc(8, 0), 45, null));
    }

    [Fact]
    public void Live_time_stops_growing_while_a_break_is_running()
    {
        // in at 04:00, break started 07:30, now 08:00: 30 of the 240 minutes are break
        Assert.Equal(210, WorkTimeCalculator.LiveWorkedMinutes(Utc(4, 0), Utc(8, 0), 0, Utc(7, 30)));
        // five minutes later the work time is unchanged
        Assert.Equal(210, WorkTimeCalculator.LiveWorkedMinutes(Utc(4, 0), Utc(8, 5), 0, Utc(7, 30)));
    }

    [Fact]
    public void Live_time_does_not_lose_a_minute_to_separate_rounding()
    {
        // elapsed 239m20s, running break 29m50s -> exactly 209m30s -> 209 (flooring each part first would give 210)
        var checkIn = Utc(4, 0, 50);
        var now = Utc(8, 0, 10);
        var breakStart = Utc(7, 30, 20);
        Assert.Equal(209, WorkTimeCalculator.LiveWorkedMinutes(checkIn, now, 0, breakStart));
    }

    [Fact]
    public void Expected_leave_time_adds_the_remaining_minutes()
    {
        Assert.Equal(Utc(12, 0), WorkTimeCalculator.ExpectedLeaveTimeUtc(Utc(8, 0), workedMinutes: 240, requiredMinutes: 480));
    }

    [Fact]
    public void Expected_leave_time_is_now_once_the_target_is_reached()
    {
        Assert.Equal(Utc(8, 0), WorkTimeCalculator.ExpectedLeaveTimeUtc(Utc(8, 0), workedMinutes: 500, requiredMinutes: 480));
    }

    [Theory]
    [InlineData(BreakType.Lunch, 45, false)]
    [InlineData(BreakType.Lunch, 46, true)]
    [InlineData(BreakType.Tea, 15, false)]
    [InlineData(BreakType.Tea, 16, true)]
    [InlineData(BreakType.Personal, 600, false)]
    public void Break_limits_flag_only_when_exceeded(BreakType type, int minutes, bool expected)
    {
        Assert.Equal(expected, WorkTimeCalculator.ExceedsBreakLimit(type, minutes, WorkSettings.Default));
    }

    [Fact]
    public void Break_limits_follow_admin_settings()
    {
        var settings = WorkSettings.Default with { LunchLimitMinutes = 60 };
        Assert.False(WorkTimeCalculator.ExceedsBreakLimit(BreakType.Lunch, 60, settings));
        Assert.True(WorkTimeCalculator.ExceedsBreakLimit(BreakType.Lunch, 61, settings));
    }
}
