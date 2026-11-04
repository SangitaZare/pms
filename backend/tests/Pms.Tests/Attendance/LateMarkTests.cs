using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Application.Settings;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Tests.Attendance;

/// <summary>Late arrivals: the rule, when the mark is decided, and how it shows in the timesheet, the report and the monthly summary.</summary>
public class LateMarkTests : AttendanceTestBase
{
    private static DateTimeOffset Ist(int day, int hour, int minute, int month = 11) => new(2026, month, day, hour, minute, 0, TimeSpan.FromHours(5.5));

    private async Task<AttendanceRecord> RecordAsync(Employee e, int day) =>
        await Db.AttendanceRecords.AsNoTracking().SingleAsync(r => r.EmployeeId == e.Id && r.WorkDate == D(day));

    private async Task SetLateAfterAsync(int minutes)
    {
        Db.SystemSettings.Add(new SystemSetting { Key = SettingKeys.LateAfterMinutes, Value = minutes.ToString(), UpdatedAtUtc = DateTime.UtcNow });
        await Db.SaveChangesAsync();
    }

    /// <summary>Checks in at the given time on 3 Nov (a Tuesday) and returns the day's record.</summary>
    private async Task<AttendanceRecord> CheckInAtAsync(int hour, int minute, int second = 0, int day = 3)
    {
        Clock.SetIst(2026, 11, day, hour, minute, second);
        await Service.CheckInAsync();
        return await RecordAsync(Rahul, day);
    }

    // ---------- the rule ----------

    [Theory]
    [InlineData(9, 30, 0, false)]
    [InlineData(9, 45, 0, false)]     // exactly the cut-off is on time
    [InlineData(9, 45, 59, false)]    // compared to the minute: 9:45 with seconds is still 9:45
    [InlineData(9, 46, 0, true)]
    [InlineData(12, 0, 0, true)]
    [InlineData(0, 5, 0, false)]      // very early
    public void Late_means_after_the_cut_off_minute_in_IST(int hour, int minute, int second, bool expected)
    {
        var checkIn = IstTime.ToUtc(D(3), new TimeOnly(hour, minute, second));

        Assert.Equal(expected, LateMarkCalculator.IsLate(checkIn, LateMarkCalculator.DefaultLateAfterMinutes, false, false, false));
    }

    [Fact]
    public void The_cut_off_is_judged_in_IST_not_UTC()
    {
        // 4:16 AM UTC is 9:46 AM IST: late, even though the UTC clock says 4.
        Assert.True(LateMarkCalculator.IsLate(new DateTime(2026, 11, 3, 4, 16, 0, DateTimeKind.Utc), 585, false, false, false));
        Assert.False(LateMarkCalculator.IsLate(new DateTime(2026, 11, 3, 4, 15, 0, DateTimeKind.Utc), 585, false, false, false));
    }

    [Fact]
    public void A_custom_cut_off_and_the_off_switch_are_honoured()
    {
        var tenFifteen = IstTime.ToUtc(D(3), new TimeOnly(10, 15));

        Assert.True(LateMarkCalculator.IsLate(tenFifteen, 600, false, false, false));     // cut-off 10:00
        Assert.False(LateMarkCalculator.IsLate(tenFifteen, 630, false, false, false));    // cut-off 10:30
        Assert.False(LateMarkCalculator.IsLate(tenFifteen, LateMarkCalculator.Off, false, false, false));
    }

    [Theory]
    [InlineData(true, false, false)]    // weekend or holiday
    [InlineData(false, true, false)]    // full day of approved leave
    [InlineData(false, false, true)]    // first-half leave: arriving after lunch is expected
    public void Days_where_arriving_late_is_expected_are_never_late(bool nonWorking, bool fullLeave, bool firstHalf)
    {
        Assert.False(LateMarkCalculator.IsLate(IstTime.ToUtc(D(3), new TimeOnly(14, 0)), 585, nonWorking, fullLeave, firstHalf));
    }

    // ---------- at check-in ----------

    [Fact]
    public async Task Checking_in_on_time_is_not_late()
    {
        var record = await CheckInAtAsync(9, 30);

        Assert.False(record.IsLate);
        Assert.False((await Service.GetTodayAsync()).IsLate);
    }

    [Fact]
    public async Task Checking_in_after_the_cut_off_is_a_late_mark_and_Today_says_so()
    {
        var record = await CheckInAtAsync(9, 46);

        Assert.True(record.IsLate);
        Assert.True((await Service.GetTodayAsync()).IsLate);
    }

    [Fact]
    public async Task A_weekend_check_in_is_not_late()
    {
        var record = await CheckInAtAsync(14, 0, day: 7);      // Saturday afternoon

        Assert.False(record.IsLate);
    }

    [Fact]
    public async Task A_holiday_check_in_is_not_late()
    {
        AddHoliday(D(3));

        Assert.False((await CheckInAtAsync(12, 0)).IsLate);
    }

    [Fact]
    public async Task Leave_decides_whether_arriving_after_the_cut_off_is_late()
    {
        AddLeave(Rahul, D(3), D(3));                                // full day of leave: working anyway, never late
        Assert.False((await CheckInAtAsync(11, 0)).IsLate);
    }

    [Fact]
    public async Task First_half_leave_is_not_late_but_second_half_leave_still_is()
    {
        var firstHalf = AddLeave(Rahul, D(3), D(3), half: true);   // AddLeave makes it a first-half leave
        Assert.False((await CheckInAtAsync(13, 30)).IsLate);

        Db.AttendanceRecords.RemoveRange(Db.AttendanceRecords);
        firstHalf.HalfDaySession = HalfDaySession.SecondHalf;
        await Db.SaveChangesAsync();
        Assert.True((await CheckInAtAsync(10, 30)).IsLate);
    }

    [Fact]
    public async Task The_admin_setting_moves_the_cut_off_for_new_check_ins()
    {
        await SetLateAfterAsync(630);      // 10:30 AM

        Assert.False((await CheckInAtAsync(10, 15)).IsLate);
    }

    [Fact]
    public async Task Changing_the_setting_later_does_not_rewrite_a_day_already_marked()
    {
        var record = await CheckInAtAsync(10, 0);
        Assert.True(record.IsLate);

        await SetLateAfterAsync(660);      // from now on 11:00

        Assert.True((await RecordAsync(Rahul, 3)).IsLate);
    }

    [Fact]
    public async Task Late_marks_can_be_switched_off()
    {
        await SetLateAfterAsync(LateMarkCalculator.Off);

        Assert.False((await CheckInAtAsync(11, 30)).IsLate);
    }

    // ---------- corrections ----------

    [Fact]
    public async Task Correcting_a_late_check_in_to_an_earlier_time_removes_the_mark()
    {
        var record = await CheckInAtAsync(10, 15);
        Clock.SetIst(2026, 11, 3, 18, 30);
        await Service.CheckOutAsync(false);
        As(Priya);

        await Service.CorrectAsync(record.Id, new CorrectAttendanceRequest(Ist(3, 9, 0), Ist(3, 18, 30), null, "Badge reader was down, he was in at nine"));

        Assert.False((await RecordAsync(Rahul, 3)).IsLate);
    }

    [Fact]
    public async Task Correcting_an_on_time_check_in_to_a_later_time_adds_the_mark()
    {
        var record = await CheckInAtAsync(9, 15);
        Clock.SetIst(2026, 11, 3, 18, 30);
        await Service.CheckOutAsync(false);
        As(Priya);

        await Service.CorrectAsync(record.Id, new CorrectAttendanceRequest(Ist(3, 10, 30), Ist(3, 18, 30), null, "Check-in time was entered wrongly"));

        Assert.True((await RecordAsync(Rahul, 3)).IsLate);
    }

    [Fact]
    public async Task Approving_a_correction_request_updates_the_mark_too()
    {
        var record = await CheckInAtAsync(10, 15);
        Clock.SetIst(2026, 11, 3, 18, 30);
        await Service.CheckOutAsync(false);
        Clock.SetIst(2026, 11, 4, 9, 0);
        var request = await Service.CreateAsync(new CreateCorrectionRequest(record.Id, Ist(3, 9, 30), Ist(3, 18, 30), "I was at my desk by 9:30 that morning"));
        As(Priya);

        await Service.ApproveAsync(request.Id, null);

        Assert.False((await RecordAsync(Rahul, 3)).IsLate);
    }

    // ---------- timesheet ----------

    [Fact]
    public async Task The_timesheet_marks_late_days_and_counts_them()
    {
        await CheckInAtAsync(9, 50, day: 2);
        Clock.SetIst(2026, 11, 2, 18, 30);
        await Service.CheckOutAsync(false);
        await CheckInAtAsync(9, 30);
        Clock.SetIst(2026, 11, 3, 18, 30);
        await Service.CheckOutAsync(false);
        Clock.SetIst(2026, 11, 4, 9, 0);

        var sheet = await Service.GetMyTimesheetAsync("2026-11");

        Assert.True(sheet.Rows.Single(r => r.Date == D(2)).IsLate);
        Assert.False(sheet.Rows.Single(r => r.Date == D(3)).IsLate);
        Assert.Equal(1, sheet.Summary.LateDays);
    }

    // ---------- report and export ----------

    [Fact]
    public async Task The_report_carries_the_mark_and_can_show_late_days_only()
    {
        await CheckInAtAsync(10, 5);          // Rahul, late
        As(Sneha);
        Clock.SetIst(2026, 11, 3, 9, 20);
        await Service.CheckInAsync();         // Sneha, on time
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var all = await Service.GetReportAsync(new AttendanceReportQuery(D(3), D(3)));
        var lateOnly = await Service.GetReportAsync(new AttendanceReportQuery(D(3), D(3), LateOnly: true));

        Assert.True(all.Items.Single(r => r.EmployeeName == "Rahul Patil").IsLate);
        Assert.False(all.Items.Single(r => r.EmployeeName == "Sneha Kulkarni").IsLate);
        Assert.Equal("Rahul Patil", Assert.Single(lateOnly.Items).EmployeeName);
        Assert.Equal(1, lateOnly.Total);          // not the Absent days worked out from the calendar
    }

    [Fact]
    public async Task The_csv_has_a_Late_column()
    {
        await CheckInAtAsync(10, 5);
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var csv = System.Text.Encoding.UTF8.GetString(await Service.ExportReportCsvAsync(new AttendanceReportQuery(D(3), D(3), LateOnly: true))).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains(",Status,Late,Corrected by HR,", csv[0]);
        Assert.Equal(2, csv.Length);                         // header and Rahul only
        Assert.EndsWith(",Missed Checkout,Yes,No,No", csv[1]);       // never checked out, so the day closed as Missed Checkout; the late mark stays
    }

    // ---------- monthly summary ----------

    [Fact]
    public async Task The_monthly_summary_counts_days_worked_and_late_days_per_person_most_late_first()
    {
        // Rahul: two days, both late. Sneha: two days, one late. Priya: one on-time day.
        foreach (var (who, day, hour, minute) in new[] { (Rahul, 2, 10, 0), (Rahul, 3, 9, 50), (Sneha, 2, 9, 20), (Sneha, 3, 10, 5), (Priya, 3, 9, 0) })
        {
            As(who);
            Clock.SetIst(2026, 11, day, hour, minute);
            await Service.CheckInAsync();
            Clock.SetIst(2026, 11, day, 18, 30);
            await Service.CheckOutAsync(false);
        }
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var summary = await Service.GetLateSummaryAsync("2026-11");

        Assert.Equal("2026-11", summary.Month);
        Assert.Equal(585, summary.LateAfterMinutes);
        Assert.Equal(new[] { "Rahul Patil", "Sneha Kulkarni", "Priya Shah" }, summary.Rows.Select(r => r.EmployeeName));
        Assert.Equal(new[] { 2, 1, 0 }, summary.Rows.Select(r => r.LateDays));
        Assert.Equal(new[] { 2, 2, 1 }, summary.Rows.Select(r => r.DaysWorked));
        Assert.All(summary.Rows, r => Assert.False(string.IsNullOrEmpty(r.Department)));
    }

    [Fact]
    public async Task Weekend_work_is_not_counted_in_the_monthly_summary()
    {
        await CheckInAtAsync(14, 0, day: 7);       // Saturday: Extra Day
        Clock.SetIst(2026, 11, 7, 18, 0);
        await Service.CheckOutAsync(false);
        Clock.SetIst(2026, 11, 9, 9, 0);
        As(Priya);

        Assert.Empty((await Service.GetLateSummaryAsync("2026-11")).Rows);
    }

    [Fact]
    public async Task The_monthly_summary_defaults_to_the_current_month_and_rejects_a_bad_one()
    {
        As(Priya);

        Assert.Equal("2026-11", (await Service.GetLateSummaryAsync(null)).Month);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.GetLateSummaryAsync("November"));
    }

    // ---------- the setting ----------

    [Theory]
    [InlineData(359, false)]
    [InlineData(360, true)]
    [InlineData(585, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public void The_late_time_is_between_6_AM_and_midnight(int minutes, bool ok)
    {
        var result = new WorkSettingsDtoValidator().TestValidate(new WorkSettingsDto(480, 360, 240, 45, 15, minutes));

        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.LateAfterMinutes); else result.ShouldHaveValidationErrorFor(x => x.LateAfterMinutes);
    }

    [Fact]
    public async Task Without_a_stored_value_the_cut_off_is_9_45_AM()
    {
        Assert.Equal(585, (await new Pms.Infrastructure.Persistence.WorkSettingsProvider(Db).GetAsync()).LateAfterMinutes);
    }
}
