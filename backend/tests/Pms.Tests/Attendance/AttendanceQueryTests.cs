using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Enums;

namespace Pms.Tests.Attendance;

public class AttendanceQueryTests : AttendanceTestBase
{
    // ---------- timesheet ----------

    [Fact]
    public async Task Timesheet_lists_every_day_newest_first_with_weekends_and_absences()
    {
        // Rahul works Monday 2 Nov; Tuesday 3 Nov is today.
        Clock.SetIst(2026, 11, 2, 9, 0);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 2, 17, 30);
        await Service.CheckOutAsync(true);
        Clock.SetIst(2026, 11, 6, 10, 0);   // the following Friday

        var sheet = await Service.GetMyTimesheetAsync("2026-11");

        Assert.Equal("2026-11", sheet.Month);
        Assert.Equal(D(5), sheet.Rows[0].Date);                                  // newest first; today (6th) is omitted until the day is over
        Assert.Equal(AttendanceStatus.HolidayWeekend, sheet.Rows.Single(r => r.Date == D(1)).Status);   // Sunday
        Assert.Equal(AttendanceStatus.FullDay, sheet.Rows.Single(r => r.Date == D(2)).Status);
        Assert.Equal(AttendanceStatus.Absent, sheet.Rows.Single(r => r.Date == D(3)).Status);           // working day, no check-in
        Assert.Equal(AttendanceStatus.HolidayWeekend, sheet.Rows.Single(r => r.Date == D(1)).Status);
        Assert.DoesNotContain(sheet.Rows, r => r.Date == D(6));                  // today, not checked in yet: the day is not over
    }

    [Fact]
    public async Task Timesheet_shows_today_live_while_the_day_is_open()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 12, 0);

        var row = (await Service.GetMyTimesheetAsync(null)).Rows.Single(r => r.Date == D(3));   // null = current month
        Assert.Equal(AttendanceStatus.InProgress, row.Status);
        Assert.Equal(150, row.WorkedMinutes);
        Assert.Null(row.CheckOutUtc);
    }

    [Fact]
    public async Task Leave_and_holidays_show_but_a_leave_spanning_a_weekend_does_not_colour_the_weekend()
    {
        Clock.SetIst(2026, 11, 10, 9, 0);
        AddLeave(Rahul, D(6), D(9));                  // Friday to Monday
        AddHoliday(D(4));                              // Wednesday

        var rows = (await Service.GetMyTimesheetAsync("2026-11")).Rows;
        Assert.Equal(AttendanceStatus.OnLeave, rows.Single(r => r.Date == D(6)).Status);
        Assert.Equal(AttendanceStatus.HolidayWeekend, rows.Single(r => r.Date == D(7)).Status);   // Saturday stays a weekend
        Assert.Equal(AttendanceStatus.HolidayWeekend, rows.Single(r => r.Date == D(8)).Status);
        Assert.Equal(AttendanceStatus.OnLeave, rows.Single(r => r.Date == D(9)).Status);
        Assert.Equal(AttendanceStatus.HolidayWeekend, rows.Single(r => r.Date == D(4)).Status);   // holiday never Absent
        Assert.Equal(AttendanceStatus.Absent, rows.Single(r => r.Date == D(5)).Status);
    }

    [Fact]
    public async Task Days_before_the_joining_date_are_not_Absent()
    {
        var newcomer = AddPerson("EMP0050", "Aisha", "Khan", Pms.Domain.Common.Roles.Employee, joined: D(5));
        As(newcomer);
        Clock.SetIst(2026, 11, 9, 9, 0);

        var rows = (await Service.GetMyTimesheetAsync("2026-11")).Rows;
        Assert.Equal(D(5), rows[^1].Date);   // starts on the joining day
        Assert.DoesNotContain(rows, r => r.Date < D(5));
    }

    [Fact]
    public async Task Pending_and_rejected_leave_does_not_show_as_leave()
    {
        Clock.SetIst(2026, 11, 5, 9, 0);
        AddLeave(Rahul, D(3), D(3), status: LeaveStatus.Pending);
        AddLeave(Rahul, D(4), D(4), status: LeaveStatus.Rejected);
        var rows = (await Service.GetMyTimesheetAsync("2026-11")).Rows;
        Assert.Equal(AttendanceStatus.Absent, rows.Single(r => r.Date == D(3)).Status);
        Assert.Equal(AttendanceStatus.Absent, rows.Single(r => r.Date == D(4)).Status);
    }

    [Fact]
    public async Task Timesheet_summary_counts_the_statuses_and_worked_time()
    {
        await WorkAFullDayAsync();                      // Tue 3 Nov: Full Day 8h
        Clock.SetIst(2026, 11, 4, 9, 0);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 15, 0);               // 6h
        await Service.CheckOutAsync(true);
        Clock.SetIst(2026, 11, 5, 9, 0);

        var s = (await Service.GetMyTimesheetAsync("2026-11")).Summary;
        Assert.Equal(1, s.FullDays);
        Assert.Equal(1, s.ShortDays);
        Assert.Equal(1, s.AbsentDays);                  // Mon 2 Nov
        Assert.Equal(480 + 360, s.TotalWorkedMinutes);
    }

    [Fact]
    public async Task A_missed_checkout_row_has_no_worked_time()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 9, 0);

        var row = (await Service.GetMyTimesheetAsync("2026-11")).Rows.Single(r => r.Date == D(3));
        Assert.Equal(AttendanceStatus.MissedCheckout, row.Status);
        Assert.Null(row.WorkedMinutes);
        Assert.Null(row.CheckOutUtc);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("November")]
    [InlineData("1999-12")]
    [InlineData("2026-11-01")]
    public async Task A_bad_month_is_a_validation_error(string month)
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.GetMyTimesheetAsync(month));
        Assert.Contains("month", ex.Errors.Keys);
    }

    [Fact]
    public async Task A_future_month_is_empty()
    {
        var sheet = await Service.GetMyTimesheetAsync("2027-03");
        Assert.Empty(sheet.Rows);
    }

    [Fact]
    public async Task An_earlier_month_is_complete_through_its_last_day()
    {
        Clock.SetIst(2026, 12, 2, 9, 0);
        var rows = (await Service.GetMyTimesheetAsync("2026-11")).Rows;
        Assert.Equal(30, rows.Count);
        Assert.Equal(D(30), rows[0].Date);
    }

    // ---------- live ----------

    [Fact]
    public async Task Live_shows_each_persons_state_and_the_tile_counts()
    {
        await Service.CheckInAsync();                          // Rahul working
        As(Sneha);
        await Service.CheckInAsync();
        await Service.StartBreakAsync(BreakType.Lunch);         // Sneha on break
        var colleague = AddPerson("EMP0030", "Divya", "Nair", Pms.Domain.Common.Roles.Employee);
        AddLeave(colleague, D(3), D(3));                        // Divya on leave
        AddPerson("EMP0031", "Karan", "Shah", Pms.Domain.Common.Roles.Employee);   // not in yet

        As(Priya);
        var live = await Service.GetLiveAsync(new LiveAttendanceQuery());

        Assert.DoesNotContain(live.Rows, r => r.EmployeeName == "System Admin");   // Admin does not clock in
        Assert.Equal(5, live.Summary.ActiveEmployees);          // Rahul, Priya, Sneha, Divya, Karan
        Assert.Equal(2, live.Summary.CheckedIn);                // Rahul + Sneha (a break still counts as checked in)
        Assert.Equal(1, live.Summary.OnBreak);
        Assert.Equal(1, live.Summary.OnLeave);
        Assert.Equal(2, live.Summary.NotCheckedIn);             // Priya, Karan
        Assert.Equal(LiveState.OnBreak, live.Rows.Single(r => r.EmployeeName == "Sneha Kulkarni").State);
        Assert.Equal(LiveState.OnLeave, live.Rows.Single(r => r.EmployeeName == "Divya Nair").State);
    }

    [Fact]
    public async Task Live_worked_time_excludes_the_break_in_progress()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 11, 30);
        await Service.StartBreakAsync(BreakType.Tea);
        Clock.SetIst(2026, 11, 3, 11, 50);

        As(Priya);
        var row = (await Service.GetLiveAsync(new LiveAttendanceQuery())).Rows.Single(r => r.EmployeeName == "Rahul Patil");
        Assert.Equal(120, row.WorkedMinutes);
        Assert.Equal(20, row.BreakMinutes);
    }

    [Fact]
    public async Task Live_on_a_weekend_does_not_report_everyone_as_missing()
    {
        Clock.SetIst(2026, 11, 7, 10, 0); // Saturday
        As(Priya);
        var live = await Service.GetLiveAsync(new LiveAttendanceQuery());
        Assert.True(live.Summary.IsNonWorkingDay);
        Assert.Equal(0, live.Summary.NotCheckedIn);
        Assert.All(live.Rows, r => Assert.Equal(LiveState.NonWorkingDay, r.State));
    }

    [Fact]
    public async Task Live_ignores_inactive_people_and_those_who_have_not_joined_yet()
    {
        Sneha.IsActive = false;
        await Db.SaveChangesAsync();
        AddPerson("EMP0050", "Aisha", "Khan", Pms.Domain.Common.Roles.Employee, joined: D(20));

        As(Priya);
        var names = (await Service.GetLiveAsync(new LiveAttendanceQuery())).Rows.Select(r => r.EmployeeName).ToList();
        Assert.DoesNotContain("Sneha Kulkarni", names);
        Assert.DoesNotContain("Aisha Khan", names);
    }

    [Fact]
    public async Task Live_search_matches_name_and_code()
    {
        As(Priya);
        Assert.Single((await Service.GetLiveAsync(new LiveAttendanceQuery(Search: "rahul"))).Rows);
        Assert.Single((await Service.GetLiveAsync(new LiveAttendanceQuery(Search: "EMP0021"))).Rows);
        Assert.Empty((await Service.GetLiveAsync(new LiveAttendanceQuery(Search: "nobody"))).Rows);
    }

    // ---------- report ----------

    [Fact]
    public async Task Report_includes_days_with_no_record_as_Absent_and_leave_days_as_On_Leave()
    {
        Clock.SetIst(2026, 11, 5, 9, 0);
        AddLeave(Sneha, D(2), D(2));
        As(Priya);

        var report = await Service.GetReportAsync(new AttendanceReportQuery(D(2), D(4), EmployeeId: Sneha.Id));
        Assert.Equal(3, report.Total);
        Assert.Equal(AttendanceStatus.OnLeave, report.Items.Single(r => r.Date == D(2)).Status);
        Assert.Equal(AttendanceStatus.Absent, report.Items.Single(r => r.Date == D(3)).Status);
        Assert.Null(report.Items.Single(r => r.Date == D(3)).RecordId);
    }

    [Fact]
    public async Task Report_filters_by_status_and_employee()
    {
        await WorkAFullDayAsync();
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var full = await Service.GetReportAsync(new AttendanceReportQuery(D(3), D(3), Status: AttendanceStatus.FullDay));
        Assert.Equal("Rahul Patil", Assert.Single(full.Items).EmployeeName);

        var absent = await Service.GetReportAsync(new AttendanceReportQuery(D(3), D(3), Status: AttendanceStatus.Absent));
        Assert.Equal(new[] { "Priya Shah", "Sneha Kulkarni" }, absent.Items.Select(i => i.EmployeeName).OrderBy(n => n).ToArray());

        var mine = await Service.GetReportAsync(new AttendanceReportQuery(D(2), D(3), EmployeeId: Rahul.Id));
        Assert.All(mine.Items, i => Assert.Equal(Rahul.Id, i.EmployeeId));
    }

    [Fact]
    public async Task Report_never_reports_today_or_the_future_as_absent_and_skips_weekends_and_holidays()
    {
        Clock.SetIst(2026, 11, 6, 9, 0);        // Friday morning
        AddHoliday(D(4));
        As(Priya);

        var report = await Service.GetReportAsync(new AttendanceReportQuery(D(1), D(30), EmployeeId: Sneha.Id));
        var days = report.Items.Select(i => i.Date).OrderBy(d => d).ToList();
        Assert.Equal(new[] { D(2), D(3), D(5) }, days);   // Mon, Tue, Thu: no weekend, no Wed holiday, nothing from today (Fri) onward
    }

    [Fact]
    public async Task Report_pages_newest_first()
    {
        Clock.SetIst(2026, 11, 13, 9, 0);
        As(Priya);
        var page1 = await Service.GetReportAsync(new AttendanceReportQuery(D(2), D(12), EmployeeId: Sneha.Id, PageSize: 4));
        Assert.Equal(9, page1.Total);                      // 9 working days between 2 and 12 Nov
        Assert.Equal(4, page1.Items.Count);
        Assert.Equal(D(12), page1.Items[0].Date);

        var page3 = await Service.GetReportAsync(new AttendanceReportQuery(D(2), D(12), EmployeeId: Sneha.Id, Page: 3, PageSize: 4));
        Assert.Single(page3.Items);                          // the 9th and oldest day
        Assert.Equal(D(2), page3.Items[0].Date);
    }

    [Fact]
    public async Task Report_flags_days_with_an_over_limit_break()
    {
        await Service.CheckInAsync();
        await Service.StartBreakAsync(BreakType.Tea);
        Clock.Advance(TimeSpan.FromMinutes(20));
        await Service.EndBreakAsync();
        Clock.SetIst(2026, 11, 3, 18, 0);
        await Service.CheckOutAsync(true);

        As(Priya);
        var row = (await Service.GetReportAsync(new AttendanceReportQuery(D(3), D(3), EmployeeId: Rahul.Id))).Items.Single();
        Assert.True(row.BreakLimitExceeded);
    }

    [Fact]
    public async Task Report_range_entirely_in_the_future_is_empty()
    {
        As(Priya);
        var report = await Service.GetReportAsync(new AttendanceReportQuery(D(20), D(25)));
        Assert.Empty(report.Items);
    }

    [Fact]
    public async Task Report_excludes_Admin_who_does_not_clock_in()
    {
        Clock.SetIst(2026, 11, 5, 9, 0);
        As(Priya);
        var report = await Service.GetReportAsync(new AttendanceReportQuery(D(2), D(4), PageSize: 100));
        Assert.DoesNotContain(report.Items, i => i.EmployeeName == "System Admin");
    }
}
