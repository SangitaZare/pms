using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Tests.Domain;

public class DayStatusCalculatorTests
{
    private static readonly WorkSettings S = WorkSettings.Default;

    [Theory]
    [InlineData(600, AttendanceStatus.FullDay)]
    [InlineData(480, AttendanceStatus.FullDay)]   // exactly 8h
    [InlineData(479, AttendanceStatus.ShortDay)]  // 7h59
    [InlineData(360, AttendanceStatus.ShortDay)]  // exactly 6h
    [InlineData(359, AttendanceStatus.HalfDay)]   // 5h59
    [InlineData(240, AttendanceStatus.HalfDay)]   // exactly 4h
    [InlineData(239, AttendanceStatus.Absent)]    // 3h59
    [InlineData(0, AttendanceStatus.Absent)]
    public void Worked_minutes_map_to_status_at_every_boundary(int worked, AttendanceStatus expected)
    {
        Assert.Equal(expected, DayStatusCalculator.ForWorkedMinutes(worked, S));
    }

    [Theory]
    [InlineData(240, AttendanceStatus.FullDay)]   // half-day leave + 4h work = Full Day
    [InlineData(239, AttendanceStatus.ShortDay)]
    [InlineData(180, AttendanceStatus.ShortDay)]
    [InlineData(179, AttendanceStatus.HalfDay)]
    [InlineData(120, AttendanceStatus.HalfDay)]
    [InlineData(119, AttendanceStatus.Absent)]
    public void Half_day_leave_halves_the_thresholds(int worked, AttendanceStatus expected)
    {
        Assert.Equal(expected, DayStatusCalculator.ForWorkedMinutes(worked, S, hasHalfDayLeave: true));
    }

    [Fact]
    public void Thresholds_follow_admin_settings()
    {
        var custom = new WorkSettings(RequiredWorkMinutes: 420, ShortDayMinutes: 300, HalfDayMinutes: 180);
        Assert.Equal(AttendanceStatus.FullDay, DayStatusCalculator.ForWorkedMinutes(420, custom));
        Assert.Equal(AttendanceStatus.ShortDay, DayStatusCalculator.ForWorkedMinutes(419, custom));
    }

    [Fact]
    public void Working_on_a_weekend_or_holiday_is_an_extra_day_with_no_penalty()
    {
        Assert.Equal(AttendanceStatus.ExtraDay, DayStatusCalculator.ForWorkedDay(true, 30, S));
        Assert.Equal(AttendanceStatus.ExtraDay, DayStatusCalculator.ForWorkedDay(true, 600, S));
    }

    [Fact]
    public void Working_on_a_normal_day_uses_the_worked_time_rules()
    {
        Assert.Equal(AttendanceStatus.ShortDay, DayStatusCalculator.ForWorkedDay(false, 400, S));
    }

    [Theory]
    [InlineData(false, false, AttendanceStatus.Absent)]        // no check-in on a working day
    [InlineData(true, false, AttendanceStatus.HolidayWeekend)] // holidays are never Absent
    [InlineData(false, true, AttendanceStatus.OnLeave)]
    [InlineData(true, true, AttendanceStatus.OnLeave)]         // approved leave wins
    public void Day_without_work(bool weekendOrHoliday, bool onLeave, AttendanceStatus expected)
    {
        Assert.Equal(expected, DayStatusCalculator.ForDayWithoutWork(weekendOrHoliday, onLeave));
    }

    [Theory]
    [InlineData(2026, 11, 7, true)]   // Saturday
    [InlineData(2026, 11, 8, true)]   // Sunday
    [InlineData(2026, 11, 6, false)]  // Friday
    [InlineData(2026, 11, 9, false)]  // Monday
    public void Weekend_detection(int y, int m, int d, bool expected)
    {
        Assert.Equal(expected, DayStatusCalculator.IsWeekend(new DateOnly(y, m, d)));
    }
}
