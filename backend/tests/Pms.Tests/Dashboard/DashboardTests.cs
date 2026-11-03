using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Attendance;
using Pms.Application.Calendar;
using Pms.Application.Dashboard;
using Pms.Domain.Enums;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Calendar;
using Pms.Infrastructure.Leaves;
using Pms.Infrastructure.Persistence;
using Pms.Tests.Support;

namespace Pms.Tests.Dashboard;

/// <summary>The dashboards run on the real attendance, leave and calendar services, so they are checked against the same rules. Today is Tue 3 Nov 2026.</summary>
public class DashboardTests : TestWorld
{
    private readonly AttendanceService _attendance;
    private readonly DashboardService _dashboard;

    public DashboardTests()
    {
        var notifier = new NotificationPublisher(Db);
        _attendance = new AttendanceService(Db, Caller, new WorkSettingsProvider(Db), notifier, Clock, NullLogger<AttendanceService>.Instance);
        var leaves = new LeaveService(Db, Caller, notifier, Clock, NullLogger<LeaveService>.Instance);
        var calendar = new CalendarService(Db, Caller, notifier, Clock, NullLogger<CalendarService>.Instance);
        _dashboard = new DashboardService(_attendance, leaves, calendar, Caller, Clock);
    }

    // ---------- the employee dashboard ----------

    [Fact]
    public async Task A_fresh_week_shows_five_weekdays_with_the_day_so_far_not_yet_judged()
    {
        var d = await _dashboard.GetEmployeeAsync();

        Assert.Equal(D(3), d.Date);
        Assert.Equal(DayState.NotCheckedIn, d.Today.State);
        Assert.Equal((D(2), D(6)), (d.Week.From, d.Week.To));
        Assert.Equal(new[] { D(2), D(3), D(4), D(5), D(6) }, d.Week.Days.Select(x => x.Date).ToArray());
        Assert.Equal(AttendanceStatus.Absent, d.Week.Days[0].Status);          // Monday passed with no check-in
        Assert.Null(d.Week.Days[1].Status);                                    // today is not over
        Assert.True(d.Week.Days[1].IsToday);
        Assert.All(d.Week.Days.Skip(2), x => { Assert.True(x.IsFuture); Assert.Null(x.Status); });
        Assert.Equal((0, 2400), (d.Week.WorkedMinutes, d.Week.TargetMinutes));   // 5 days of 8h
    }

    [Fact]
    public async Task Worked_time_adds_up_across_the_week_including_the_day_in_progress()
    {
        Clock.SetIst(2026, 11, 2, 9, 0);
        await _attendance.CheckInAsync();
        Clock.SetIst(2026, 11, 2, 18, 0);
        await _attendance.CheckOutAsync(confirmShortDay: true);   // Monday: 9h
        Clock.SetIst(2026, 11, 3, 9, 30);
        await _attendance.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 12, 0);                         // Tuesday so far: 2h 30m

        var week = (await _dashboard.GetEmployeeAsync()).Week;

        Assert.Equal(540, week.Days[0].WorkedMinutes);
        Assert.Equal(AttendanceStatus.FullDay, week.Days[0].Status);
        Assert.Equal(150, week.Days[1].WorkedMinutes);
        Assert.Equal(AttendanceStatus.InProgress, week.Days[1].Status);
        Assert.Equal(690, week.WorkedMinutes);
    }

    [Fact]
    public async Task The_weeks_total_follows_the_timesheet_and_the_today_card()
    {
        await _attendance.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 11, 0);

        var d = await _dashboard.GetEmployeeAsync();
        Assert.Equal(d.Today.WorkedMinutes, d.Week.Days.Single(x => x.IsToday).WorkedMinutes);
        Assert.Equal((await _attendance.GetMyTimesheetAsync("2026-11")).Rows.Single(r => r.Date == D(3)).WorkedMinutes, d.Today.WorkedMinutes);
    }

    [Fact]
    public async Task Holidays_leave_and_half_day_leave_lower_the_weeks_target()
    {
        AddHoliday(D(4));                          // Wed: no target
        AddLeave(Rahul, D(5), D(5));               // Thu: full leave, no target
        AddLeave(Rahul, D(6), D(6), half: true);   // Fri: half day, 4h target

        var week = (await _dashboard.GetEmployeeAsync()).Week;

        Assert.Equal(new[] { 480, 480, 0, 0, 240 }, week.Days.Select(x => x.TargetMinutes).ToArray());
        Assert.Equal(AttendanceStatus.HolidayWeekend, week.Days[2].Status);
        Assert.Equal(AttendanceStatus.OnLeave, week.Days[3].Status);
        Assert.Equal(AttendanceStatus.OnLeave, week.Days[4].Status);
        Assert.Equal(1200, week.TargetMinutes);
    }

    [Fact]
    public async Task Days_before_joining_have_no_target_and_are_not_absent()
    {
        var newcomer = AddPerson("EMP0050", "Aisha", "Khan", Pms.Domain.Common.Roles.Employee, joined: D(4));
        As(newcomer);

        var week = (await _dashboard.GetEmployeeAsync()).Week;

        Assert.Equal(new[] { 0, 0, 480, 480, 480 }, week.Days.Select(x => x.TargetMinutes).ToArray());
        Assert.Null(week.Days[0].Status);
        Assert.Null(week.Days[1].Status);
    }

    [Fact]
    public async Task On_a_Monday_morning_the_whole_week_is_still_ahead()
    {
        Clock.SetIst(2026, 11, 9, 8, 0);
        var week = (await _dashboard.GetEmployeeAsync()).Week;
        Assert.Equal((D(9), D(13)), (week.From, week.To));
        Assert.True(week.Days[0].IsToday);
        Assert.All(week.Days.Skip(1), x => Assert.True(x.IsFuture));
    }

    [Fact]
    public async Task At_the_weekend_the_week_is_still_that_weeks_monday_to_friday()
    {
        Clock.SetIst(2026, 11, 7, 11, 0);   // Saturday
        var d = await _dashboard.GetEmployeeAsync();
        Assert.Equal((D(2), D(6)), (d.Week.From, d.Week.To));
        Assert.True(d.Today.IsNonWorkingDay);
        Assert.DoesNotContain(d.Week.Days, x => x.IsToday);
        Assert.All(d.Week.Days, x => Assert.False(x.IsFuture));
    }

    [Fact]
    public async Task Leave_balance_totals_the_limited_types_and_counts_pending_requests()
    {
        AddLeave(Rahul, D(10), D(12), days: 3);                              // 3 approved Casual
        AddLeave(Rahul, D(17), D(17), status: LeaveStatus.Pending, days: 1);
        AddLeave(Rahul, D(18), D(18), status: LeaveStatus.Rejected, days: 1);
        AddLeave(Rahul, D(19), D(19), typeId: UnpaidId, days: 40);           // unpaid has no limit to subtract from

        var d = await _dashboard.GetEmployeeAsync();

        Assert.Equal(4, d.LeaveBalances.Count);
        Assert.Equal((12 - 3 - 1) + 6 + 12, d.TotalLeaveAvailable);
        Assert.Equal(1, d.PendingLeaveRequests);
    }

    [Fact]
    public async Task Recent_requests_are_the_newest_five()
    {
        for (var i = 1; i <= 7; i++)
            AddLeave(Rahul, D(9 + i), D(9 + i), days: 1);   // each saved after the last, so applied-at rises
        AddLeave(Sneha, D(10), D(10));

        var recent = (await _dashboard.GetEmployeeAsync()).RecentLeaveRequests;

        Assert.Equal(5, recent.Count);
        Assert.All(recent, r => Assert.Equal("Rahul Patil", r.EmployeeName));
        Assert.Equal(recent.OrderByDescending(r => r.AppliedAtUtc).ThenByDescending(r => r.Id).Select(r => r.Id), recent.Select(r => r.Id));
    }

    [Fact]
    public async Task Upcoming_holidays_are_the_next_three_and_never_events()
    {
        AddHoliday(D(1, 10), title: "Long past");
        AddEvent(D(5), null, "Town Hall", CalendarEventType.Event);
        AddHoliday(D(14), title: "Guru Nanak Jayanti");
        AddHoliday(D(25, 12), title: "Christmas");
        AddHoliday(D(26, 12), title: "Boxing Day");
        AddHoliday(D(1, 1).AddYears(1), title: "New Year");

        var holidays = (await _dashboard.GetEmployeeAsync()).UpcomingHolidays;

        Assert.Equal(new[] { "Guru Nanak Jayanti", "Christmas", "Boxing Day" }, holidays.Select(h => h.Title).ToArray());
    }

    [Fact]
    public async Task HR_can_use_the_employee_dashboard_for_their_own_attendance()
    {
        As(Priya);
        await _attendance.CheckInAsync();
        var d = await _dashboard.GetEmployeeAsync();
        Assert.Equal(DayState.Working, d.Today.State);
    }

    // ---------- the HR dashboard ----------

    [Fact]
    public async Task The_tiles_count_the_company_today()
    {
        await _attendance.CheckInAsync();                                  // Rahul working
        As(Sneha);
        await _attendance.CheckInAsync();
        await _attendance.StartBreakAsync(BreakType.Lunch);                // Sneha on break
        var divya = AddPerson("EMP0030", "Divya", "Nair", Pms.Domain.Common.Roles.Employee);
        AddLeave(divya, D(3), D(3));                                       // Divya on leave
        AddLeave(Rahul, D(10), D(10), status: LeaveStatus.Pending);
        As(Priya);

        var t = (await _dashboard.GetHrAsync(new HrDashboardQuery())).Tiles;

        Assert.Equal((4, 2, 1, 1, 1, 1, false), (t.ActiveEmployees, t.CheckedIn, t.OnBreak, t.OnLeave, t.NotCheckedIn, t.PendingLeaveRequests, t.IsNonWorkingDay));
    }

    [Fact]
    public async Task The_live_table_excludes_Admin_and_a_filter_narrows_it_without_changing_the_tiles()
    {
        As(Priya);
        var all = await _dashboard.GetHrAsync(new HrDashboardQuery());
        Assert.DoesNotContain(all.LiveAttendance, r => r.EmployeeName == "System Admin");
        Assert.Equal(3, all.LiveAttendance.Count);

        var narrowed = await _dashboard.GetHrAsync(new HrDashboardQuery(Search: "sneha"));
        Assert.Single(narrowed.LiveAttendance);
        Assert.Equal(all.Tiles, narrowed.Tiles);            // tiles still describe everyone

        var empty = await _dashboard.GetHrAsync(new HrDashboardQuery(Search: "nobody"));
        Assert.Empty(empty.LiveAttendance);
        Assert.Equal(3, empty.Tiles.ActiveEmployees);
    }

    [Fact]
    public async Task Pending_requests_show_the_oldest_five_but_the_tile_counts_them_all()
    {
        for (var i = 1; i <= 7; i++)
            AddLeave(i % 2 == 0 ? Rahul : Sneha, D(9 + i), D(9 + i), status: LeaveStatus.Pending, days: 1);
        AddLeave(Rahul, D(30), D(30), status: LeaveStatus.Approved);
        As(Priya);

        var d = await _dashboard.GetHrAsync(new HrDashboardQuery());

        Assert.Equal(7, d.Tiles.PendingLeaveRequests);
        Assert.Equal(5, d.PendingRequests.Count);
        Assert.All(d.PendingRequests, r => Assert.Equal(LeaveStatus.Pending, r.Status));
        Assert.Equal(d.PendingRequests.OrderBy(r => r.AppliedAtUtc).ThenBy(r => r.Id).Select(r => r.Id), d.PendingRequests.Select(r => r.Id));
    }

    [Fact]
    public async Task On_leave_today_and_this_week_come_from_approved_leave_only()
    {
        AddLeave(Rahul, D(3), D(3));                                         // today
        AddLeave(Sneha, D(5), D(6));                                         // later this week
        AddLeave(Rahul, D(12), D(12));                                       // next week
        AddLeave(Sneha, D(4), D(4), status: LeaveStatus.Pending);            // not approved
        As(Priya);

        var d = await _dashboard.GetHrAsync(new HrDashboardQuery());

        Assert.Equal(new[] { "Rahul Patil" }, d.OnLeaveToday.Select(l => l.EmployeeName).ToArray());
        Assert.Equal(new[] { "Rahul Patil", "Sneha Kulkarni" }, d.OnLeaveThisWeek.Select(l => l.EmployeeName).ToArray());
        Assert.Equal("Casual Leave", d.OnLeaveToday[0].LeaveType);
    }

    [Fact]
    public async Task Nobody_is_on_leave_today_on_a_weekend_even_if_their_leave_runs_across_it()
    {
        AddLeave(Rahul, D(6), D(9));          // Friday to Monday
        Clock.SetIst(2026, 11, 7, 10, 0);     // Saturday
        As(Priya);

        var d = await _dashboard.GetHrAsync(new HrDashboardQuery());

        Assert.True(d.Tiles.IsNonWorkingDay);
        Assert.Empty(d.OnLeaveToday);
        Assert.Single(d.OnLeaveThisWeek);      // the week view still shows the leave
    }

    [Fact]
    public async Task HR_gets_their_own_today_card_and_Admin_does_not()
    {
        As(Priya);
        var hr = await _dashboard.GetHrAsync(new HrDashboardQuery());
        Assert.NotNull(hr.MyToday);
        Assert.Equal(DayState.NotCheckedIn, hr.MyToday!.State);

        As(Admin);
        Assert.Null((await _dashboard.GetHrAsync(new HrDashboardQuery())).MyToday);
    }

    [Fact]
    public async Task Upcoming_holidays_birthdays_and_anniversaries_look_a_month_ahead()
    {
        AddHoliday(D(14), title: "Guru Nanak Jayanti");
        AddEvent(D(10), null, "Town Hall", CalendarEventType.Event);
        Sneha.DateOfBirth = new DateOnly(1996, 11, 20);                          // within 30 days
        Rahul.DateOfBirth = new DateOnly(1997, 12, 25);                          // beyond 30 days
        Rahul.DateOfJoining = new DateOnly(2023, 11, 12);                        // 3rd anniversary on 12 Nov
        await Db.SaveChangesAsync();
        As(Priya);

        var d = await _dashboard.GetHrAsync(new HrDashboardQuery());

        Assert.Equal(new[] { "Town Hall", "Guru Nanak Jayanti" }, d.UpcomingHolidays.Select(h => h.Title).ToArray());   // holidays and events, soonest first
        Assert.Contains(d.UpcomingBirthdays, b => b.Title == "Sneha Kulkarni" && b.Start == D(20));
        Assert.DoesNotContain(d.UpcomingBirthdays, b => b.Title == "Rahul Patil");
        Assert.Contains(d.UpcomingAnniversaries, a => a.Title == "Rahul Patil" && a.Subtitle == "3 years");
    }

    [Fact]
    public async Task The_dashboards_cover_the_same_figures_as_the_screens_behind_them()
    {
        await _attendance.CheckInAsync();
        As(Priya);

        var live = await _attendance.GetLiveAsync(new LiveAttendanceQuery());
        var tiles = (await _dashboard.GetHrAsync(new HrDashboardQuery())).Tiles;

        Assert.Equal(live.Summary.CheckedIn, tiles.CheckedIn);
        Assert.Equal(live.Summary.NotCheckedIn, tiles.NotCheckedIn);
        Assert.Equal(live.Summary.ActiveEmployees, tiles.ActiveEmployees);
    }

    [Fact]
    public void The_search_text_is_limited()
    {
        var v = new HrDashboardQueryValidator();
        v.TestValidate(new HrDashboardQuery(new string('a', 100))).ShouldNotHaveAnyValidationErrors();
        v.TestValidate(new HrDashboardQuery(new string('a', 101))).ShouldHaveValidationErrorFor(x => x.Search);
    }
}
