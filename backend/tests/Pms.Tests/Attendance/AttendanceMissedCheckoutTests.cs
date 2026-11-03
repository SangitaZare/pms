using Microsoft.EntityFrameworkCore;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Enums;

namespace Pms.Tests.Attendance;

public class AttendanceMissedCheckoutTests : AttendanceTestBase
{
    [Fact]
    public async Task A_day_still_open_at_11_59_PM_is_closed_as_Missed_Checkout()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 23, 58, 59);
        Assert.Equal(0, await Service.CloseStaleDaysAsync()); // one second early: still open

        Clock.SetIst(2026, 11, 3, 23, 59);
        Assert.Equal(1, await Service.CloseStaleDaysAsync());

        var record = await Db.AttendanceRecords.SingleAsync();
        Assert.Equal(AttendanceStatus.MissedCheckout, record.Status);
        Assert.Null(record.CheckOutUtc);   // no check-out time exists until HR sets one
        Assert.Equal(0, record.WorkedMinutes);
    }

    [Fact]
    public async Task Running_the_job_again_closes_nothing_more()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 0, 5);
        Assert.Equal(1, await Service.CloseStaleDaysAsync());
        Assert.Equal(0, await Service.CloseStaleDaysAsync());
        Assert.Equal(2, await Db.Notifications.CountAsync()); // employee + the one HR person, not doubled
    }

    [Fact]
    public async Task The_employee_and_HR_are_notified()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 0, 1);
        await Service.CloseStaleDaysAsync();

        var mine = await Db.Notifications.SingleAsync(n => n.RecipientEmployeeId == Rahul.Id);
        Assert.Equal("You did not check out on 3 Nov", mine.Message);
        Assert.Equal(NotificationType.MissedCheckout, mine.Type);

        var hr = await Db.Notifications.SingleAsync(n => n.RecipientEmployeeId == Priya.Id);
        Assert.Equal("Rahul Patil did not check out on 3 Nov", hr.Message);
        Assert.DoesNotContain(await Db.Notifications.ToListAsync(), n => n.RecipientEmployeeId == Admin.Id); // Admin is not HR
    }

    [Fact]
    public async Task An_HR_employee_who_misses_checkout_is_told_once()
    {
        As(Priya);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 0, 1);
        await Service.CloseStaleDaysAsync();
        Assert.Single(await Db.Notifications.Where(n => n.RecipientEmployeeId == Priya.Id).ToListAsync());
    }

    [Fact]
    public async Task A_break_still_running_at_the_cutoff_ends_at_the_cutoff()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 23, 0);
        await Service.StartBreakAsync(BreakType.Personal);
        Clock.SetIst(2026, 11, 4, 8, 0); // the server was down overnight

        await Service.CloseStaleDaysAsync();

        var brk = await Db.AttendanceBreaks.SingleAsync();
        Assert.Equal(59, brk.Minutes);                        // 11:00 PM to 11:59 PM, not to 8 AM
        Assert.NotNull(brk.EndUtc);
        Assert.Equal(59, (await Db.AttendanceRecords.SingleAsync()).BreakMinutes);
    }

    [Fact]
    public async Task The_job_catches_up_after_downtime()
    {
        await Service.CheckInAsync();
        As(Sneha);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 6, 9, 0); // three days later
        Assert.Equal(2, await Service.CloseStaleDaysAsync());
    }

    [Fact]
    public async Task The_next_morning_starts_a_fresh_day_even_if_the_job_never_ran()
    {
        await Service.CheckInAsync();                  // Tuesday, never checked out
        Clock.SetIst(2026, 11, 4, 9, 30);              // Wednesday morning, job has not run

        var today = await Service.CheckInAsync();      // the stale day is closed on the way in
        Assert.Equal(DayState.Working, today.State);
        Assert.Equal(D(4), today.Date);
        Assert.Equal(AttendanceStatus.MissedCheckout, (await Db.AttendanceRecords.SingleAsync(r => r.WorkDate == D(3))).Status);
    }

    [Fact]
    public async Task Acting_after_the_cutoff_on_the_same_night_explains_the_day_is_closed()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 23, 59, 30);

        var brk = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.StartBreakAsync(BreakType.Tea));
        Assert.Equal("day_closed", brk.Code);
        var checkout = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CheckOutAsync(true));
        Assert.Equal("day_closed", checkout.Code);
        Assert.Equal(DayState.MissedCheckout, (await Service.GetTodayAsync()).State);
    }

    [Fact]
    public async Task A_day_that_was_checked_out_is_never_closed_by_the_job()
    {
        await WorkAFullDayAsync();
        Clock.SetIst(2026, 11, 4, 1, 0);
        Assert.Equal(0, await Service.CloseStaleDaysAsync());
        Assert.Equal(AttendanceStatus.FullDay, (await Db.AttendanceRecords.SingleAsync()).Status);
    }
}
