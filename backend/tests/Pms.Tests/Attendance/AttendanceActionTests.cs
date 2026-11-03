using Microsoft.EntityFrameworkCore;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Enums;

namespace Pms.Tests.Attendance;

public class AttendanceActionTests : AttendanceTestBase
{
    // ---------- check in ----------

    [Fact]
    public async Task Before_anything_the_day_is_not_checked_in()
    {
        var today = await Service.GetTodayAsync();
        Assert.Equal(DayState.NotCheckedIn, today.State);
        Assert.Null(today.Status);
        Assert.Equal(480, today.RequiredMinutes);
        Assert.Equal(480, today.RemainingMinutes);
    }

    [Fact]
    public async Task Check_in_starts_the_timer()
    {
        var today = await Service.CheckInAsync();

        Assert.Equal(DayState.Working, today.State);
        Assert.Equal(AttendanceStatus.InProgress, today.Status);
        Assert.Equal(D(3), today.Date);
        Assert.Equal(Clock.GetUtcNow().UtcDateTime, today.CheckInUtc);
        Assert.Equal(0, today.WorkedSeconds);
    }

    [Fact]
    public async Task Checking_in_twice_is_refused()
    {
        await Service.CheckInAsync();
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckInAsync());
        Assert.Equal("already_checked_in", ex.Code);
        Assert.Equal(1, await Db.AttendanceRecords.CountAsync());
    }

    [Fact]
    public async Task After_checking_out_the_employee_cannot_check_in_again_that_day()
    {
        await WorkAFullDayAsync();
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckInAsync());
    }

    [Fact]
    public async Task Refreshing_the_page_loses_nothing()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 11, 0);

        var again = await NewService().GetTodayAsync(); // a brand new request, as after closing the browser
        Assert.Equal(DayState.Working, again.State);
        Assert.Equal(90 * 60, again.WorkedSeconds);
    }

    [Fact]
    public async Task The_work_date_is_the_IST_date_not_the_UTC_date()
    {
        Clock.SetIst(2026, 11, 4, 0, 30); // 7:00 PM UTC on the 3rd, but already the 4th in India
        var today = await Service.CheckInAsync();
        Assert.Equal(D(4), today.Date);
        Assert.Equal(D(4), (await Db.AttendanceRecords.SingleAsync()).WorkDate);
    }

    [Fact]
    public async Task Check_in_is_closed_from_11_59_PM()
    {
        Clock.SetIst(2026, 11, 3, 23, 58);
        await Service.CheckInAsync(); // still allowed one minute before the close

        As(Sneha);
        Clock.SetIst(2026, 11, 3, 23, 59);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckInAsync());
        Assert.Equal("checkin_closed", ex.Code);
    }

    [Fact]
    public async Task Check_in_waits_for_the_joining_date()
    {
        var newcomer = AddPerson("EMP0050", "Aisha", "Khan", Pms.Domain.Common.Roles.Employee, joined: D(10));
        As(newcomer);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckInAsync());
        Assert.Equal("before_joining", ex.Code);
    }

    [Fact]
    public async Task An_inactive_employee_cannot_check_in()
    {
        Rahul.IsActive = false;
        await Db.SaveChangesAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => Service.CheckInAsync());
    }

    [Fact]
    public async Task Weekend_work_is_recorded_without_asking_for_confirmation()
    {
        Clock.SetIst(2026, 11, 7, 10, 0); // Saturday
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 7, 12, 0);

        var done = await Service.CheckOutAsync(confirmShortDay: false);
        Assert.Equal(AttendanceStatus.ExtraDay, done.Status);
        Assert.Equal(120, done.WorkedMinutes);
    }

    [Fact]
    public async Task Holiday_work_is_an_extra_day()
    {
        AddHoliday(D(3));
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 10, 30);
        Assert.True((await Service.GetTodayAsync()).IsNonWorkingDay);
        Assert.Equal(AttendanceStatus.ExtraDay, (await Service.CheckOutAsync(false)).Status);
    }

    // ---------- breaks ----------

    [Fact]
    public async Task A_break_needs_a_check_in_first()
    {
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.StartBreakAsync(BreakType.Lunch));
        Assert.Equal("not_checked_in", ex.Code);
    }

    [Fact]
    public async Task A_second_break_cannot_start_while_one_is_running()
    {
        await Service.CheckInAsync();
        await Service.StartBreakAsync(BreakType.Tea);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.StartBreakAsync(BreakType.Lunch));
        Assert.Equal("break_running", ex.Code);
    }

    [Fact]
    public async Task Ending_a_break_that_is_not_running_is_refused()
    {
        await Service.CheckInAsync();
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.EndBreakAsync());
        Assert.Equal("no_running_break", ex.Code);
    }

    [Fact]
    public async Task The_work_timer_pauses_during_a_break_and_resumes_after()
    {
        await Service.CheckInAsync();                       // 9:30
        Clock.SetIst(2026, 11, 3, 12, 0);                   // 2h30 worked
        var onBreak = await Service.StartBreakAsync(BreakType.Lunch);
        Assert.Equal(DayState.OnBreak, onBreak.State);
        Assert.Equal(150, onBreak.WorkedMinutes);

        Clock.SetIst(2026, 11, 3, 12, 40);                  // 40 minutes pass
        var stillPaused = await Service.GetTodayAsync();
        Assert.Equal(150, stillPaused.WorkedMinutes);
        Assert.Equal(150 * 60, stillPaused.WorkedSeconds);
        Assert.Equal(40, stillPaused.BreakMinutes);

        await Service.EndBreakAsync();
        Clock.SetIst(2026, 11, 3, 13, 10);
        Assert.Equal(180, (await Service.GetTodayAsync()).WorkedMinutes);   // timer ran for 30 more minutes
    }

    [Fact]
    public async Task Expected_leave_time_moves_with_each_break()
    {
        await Service.CheckInAsync();                       // 9:30 -> without breaks the target is reached at 5:30 PM
        Clock.SetIst(2026, 11, 3, 12, 0);
        await Service.StartBreakAsync(BreakType.Lunch);
        Clock.SetIst(2026, 11, 3, 12, 45);
        await Service.EndBreakAsync();
        Clock.SetIst(2026, 11, 3, 14, 0);

        var today = await Service.GetTodayAsync();
        Assert.Equal(225, today.WorkedMinutes);             // 4h30 elapsed - 45m break
        Assert.Equal(255, today.RemainingMinutes);
        Assert.Equal(Clock.GetUtcNow().UtcDateTime.AddMinutes(255), today.ExpectedLeaveTimeUtc);   // 6:15 PM, as in the design
    }

    [Theory]
    [InlineData(BreakType.Lunch, 45, false)]
    [InlineData(BreakType.Lunch, 46, true)]
    [InlineData(BreakType.Tea, 15, false)]
    [InlineData(BreakType.Tea, 16, true)]
    [InlineData(BreakType.Personal, 120, false)]
    public async Task Over_the_limit_is_flagged_but_never_blocked(BreakType type, int minutes, bool flagged)
    {
        await Service.CheckInAsync();
        await Service.StartBreakAsync(type);
        Clock.Advance(TimeSpan.FromMinutes(minutes));
        var after = await Service.EndBreakAsync();

        Assert.Equal(flagged, after.Breaks.Single().ExceededLimit);
        Assert.Equal(minutes, after.Breaks.Single().Minutes);
    }

    [Fact]
    public async Task A_running_break_shows_the_warning_live()
    {
        await Service.CheckInAsync();
        await Service.StartBreakAsync(BreakType.Tea);
        Clock.Advance(TimeSpan.FromMinutes(14));
        Assert.False((await Service.GetTodayAsync()).Breaks.Single().ExceededLimit);
        Clock.Advance(TimeSpan.FromMinutes(2));

        var live = (await Service.GetTodayAsync()).Breaks.Single();
        Assert.True(live.ExceededLimit);
        Assert.True(live.IsRunning);
        Assert.Equal(15, live.LimitMinutes);
    }

    [Fact]
    public async Task Personal_breaks_have_no_limit_to_show()
    {
        await Service.CheckInAsync();
        var today = await Service.StartBreakAsync(BreakType.Personal);
        Assert.Null(today.Breaks.Single().LimitMinutes);
    }

    [Fact]
    public async Task Any_number_of_breaks_add_up()
    {
        await Service.CheckInAsync();
        foreach (var minutes in new[] { 10, 20, 5 })
        {
            Clock.Advance(TimeSpan.FromMinutes(60));
            await Service.StartBreakAsync(BreakType.Personal);
            Clock.Advance(TimeSpan.FromMinutes(minutes));
            await Service.EndBreakAsync();
        }

        var today = await Service.GetTodayAsync();
        Assert.Equal(3, today.Breaks.Count);
        Assert.Equal(35, today.BreakMinutes);
    }

    [Fact]
    public async Task No_break_can_start_after_checking_out()
    {
        await WorkAFullDayAsync();
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.StartBreakAsync(BreakType.Tea));
        Assert.Equal("already_checked_out", ex.Code);
    }

    // ---------- check out ----------

    [Fact]
    public async Task The_spec_example_is_a_full_day()
    {
        await WorkAFullDayAsync();   // in 9:30 AM, lunch 45m, tea 15m, out 6:30 PM

        var today = await Service.GetTodayAsync();
        Assert.Equal(DayState.CheckedOut, today.State);
        Assert.Equal(480, today.WorkedMinutes);          // 9h elapsed - 1h of breaks
        Assert.Equal(60, today.BreakMinutes);
        Assert.Equal(AttendanceStatus.FullDay, today.Status);
        Assert.Equal(0, today.RemainingMinutes);
        Assert.Null(today.ExpectedLeaveTimeUtc);
    }

    [Theory]
    [InlineData(480, AttendanceStatus.FullDay)]
    [InlineData(479, AttendanceStatus.ShortDay)]
    [InlineData(360, AttendanceStatus.ShortDay)]
    [InlineData(359, AttendanceStatus.HalfDay)]
    [InlineData(240, AttendanceStatus.HalfDay)]
    [InlineData(239, AttendanceStatus.Absent)]
    [InlineData(0, AttendanceStatus.Absent)]
    public async Task Day_status_follows_the_worked_time_boundaries(int minutes, AttendanceStatus expected)
    {
        await Service.CheckInAsync();
        Clock.Advance(TimeSpan.FromMinutes(minutes));
        var done = await Service.CheckOutAsync(confirmShortDay: true);

        Assert.Equal(expected, done.Status);
        Assert.Equal(minutes, done.WorkedMinutes);
    }

    [Fact]
    public async Task Leaving_early_asks_for_confirmation_with_the_spec_wording_and_changes_nothing()
    {
        await Service.CheckInAsync();
        Clock.Advance(TimeSpan.FromMinutes(400)); // 6h 40m

        var ex = await Assert.ThrowsAsync<ConfirmationRequiredException>(() => Service.CheckOutAsync(false));
        Assert.Equal("You have worked 6h 40m. Today will be marked Short Day. Check out anyway?", ex.Message);
        Assert.Equal("confirmation_required", ex.Code);
        Assert.Equal(400, ex.Details["workedMinutes"]);
        Assert.Equal("ShortDay", ex.Details["projectedStatus"]);

        Assert.Equal(DayState.Working, (await Service.GetTodayAsync()).State); // still working: nothing was saved
        var done = await Service.CheckOutAsync(confirmShortDay: true);
        Assert.Equal(AttendanceStatus.ShortDay, done.Status);
    }

    [Theory]
    [InlineData(300, "5h 00m", "Half Day")]
    [InlineData(100, "1h 40m", "Absent")]
    [InlineData(30, "30m", "Absent")]
    public async Task The_confirmation_names_the_status_it_will_get(int minutes, string worked, string label)
    {
        await Service.CheckInAsync();
        Clock.Advance(TimeSpan.FromMinutes(minutes));
        var ex = await Assert.ThrowsAsync<ConfirmationRequiredException>(() => Service.CheckOutAsync(false));
        Assert.Equal($"You have worked {worked}. Today will be marked {label}. Check out anyway?", ex.Message);
    }

    [Fact]
    public async Task Checking_out_during_a_break_ends_the_break_first()
    {
        await Service.CheckInAsync();                      // 9:30
        Clock.SetIst(2026, 11, 3, 17, 0);
        await Service.StartBreakAsync(BreakType.Personal);  // 7h30 worked
        Clock.SetIst(2026, 11, 3, 18, 30);                  // 90 minutes on break

        var done = await Service.CheckOutAsync(confirmShortDay: true);
        Assert.Equal(90, done.BreakMinutes);
        Assert.Equal(450, done.WorkedMinutes);              // 9h elapsed - 1h30 break
        Assert.All(done.Breaks, b => Assert.False(b.IsRunning));
        Assert.Equal(DayState.CheckedOut, done.State);
    }

    [Fact]
    public async Task Checking_out_twice_or_before_checking_in_is_refused()
    {
        var before = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckOutAsync(true));
        Assert.Equal("not_checked_in", before.Code);

        await WorkAFullDayAsync();
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckOutAsync(true));
        Assert.Equal("already_checked_out", twice.Code);
    }

    [Fact]
    public async Task Half_day_leave_halves_the_target_so_four_hours_is_a_full_day()
    {
        AddLeave(Rahul, D(3), D(3), half: true);
        await Service.CheckInAsync();
        Assert.Equal(240, (await Service.GetTodayAsync()).RequiredMinutes);

        Clock.Advance(TimeSpan.FromMinutes(240));
        var done = await Service.CheckOutAsync(confirmShortDay: false); // no confirmation needed: it is a Full Day
        Assert.Equal(AttendanceStatus.FullDay, done.Status);
    }

    [Fact]
    public async Task A_pending_leave_request_changes_nothing()
    {
        AddLeave(Rahul, D(3), D(3), status: LeaveStatus.Pending);
        await Service.CheckInAsync();
        Assert.False((await Service.GetTodayAsync()).OnLeaveToday);
    }

    [Fact]
    public async Task Settings_changed_by_Admin_are_used()
    {
        Db.SystemSettings.AddRange(
            new Pms.Domain.Entities.SystemSetting { Key = "RequiredWorkMinutes", Value = "420" },   // 7 hours
            new Pms.Domain.Entities.SystemSetting { Key = "LunchLimitMinutes", Value = "30" });
        await Db.SaveChangesAsync();

        await Service.CheckInAsync();
        Assert.Equal(420, (await Service.GetTodayAsync()).RequiredMinutes);
        await Service.StartBreakAsync(BreakType.Lunch);
        Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.True((await Service.EndBreakAsync()).Breaks.Single().ExceededLimit);
    }

    [Fact]
    public async Task Two_people_have_separate_days()
    {
        await Service.CheckInAsync();
        As(Sneha);
        Assert.Equal(DayState.NotCheckedIn, (await Service.GetTodayAsync()).State);
        await Service.CheckInAsync();
        Assert.Equal(2, await Db.AttendanceRecords.CountAsync());
    }
}
