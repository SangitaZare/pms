using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Common;
using Pms.Domain.Enums;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Persistence;

namespace Pms.Tests.Leaves;

public class LeaveDecisionTests : LeaveTestBase
{
    private async Task<int> PendingAsync(int from = 10, int? to = 11)
    {
        var leave = await ApplyAsRahulAsync(from, to);
        Db.Notifications.RemoveRange(Db.Notifications);   // keep each test's notifications to the one it is about
        await Db.SaveChangesAsync();
        return leave.Id;
    }

    // ---------- approve ----------

    [Fact]
    public async Task Approving_records_the_reviewer_and_tells_the_employee()
    {
        var id = await PendingAsync();
        As(Priya);
        Clock.SetIst(2026, 11, 3, 15, 0);

        var approved = await Service.ApproveAsync(id, "Enjoy the break");

        Assert.Equal(LeaveStatus.Approved, approved.Status);
        Assert.Equal("Priya Shah", approved.ReviewedBy);
        Assert.Equal("Enjoy the break", approved.ReviewComment);
        Assert.NotNull(approved.ReviewedAtUtc);
        Assert.True(approved.CanRevoke);

        var note = await Db.Notifications.SingleAsync();
        Assert.Equal(Rahul.Id, note.RecipientEmployeeId);
        Assert.Equal("Your Casual Leave for 10–11 Nov was approved", note.Message);
        Assert.Equal(NotificationType.LeaveApproved, note.Type);
    }

    [Fact]
    public async Task The_comment_is_optional_on_approval()
    {
        var id = await PendingAsync();
        As(Priya);
        Assert.Null((await Service.ApproveAsync(id, null)).ReviewComment);
        var other = await PendingAsync(17, 18);
        As(Priya);   // PendingAsync applies as Rahul
        Assert.Null((await Service.ApproveAsync(other, "   ")).ReviewComment);
    }

    [Fact]
    public async Task Approving_moves_days_from_pending_to_used_without_changing_what_is_available()
    {
        var id = await PendingAsync();
        As(Rahul);
        var before = (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId);
        Assert.Equal((0m, 2m, 10m), (before.Used, before.Pending, before.Available!.Value));

        As(Priya);
        await Service.ApproveAsync(id, null);

        As(Rahul);
        var after = (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId);
        Assert.Equal((2m, 0m, 10m), (after.Used, after.Pending, after.Available!.Value));
    }

    [Fact]
    public async Task Only_a_pending_request_can_be_decided()
    {
        var id = await PendingAsync();
        As(Priya);
        await Service.ApproveAsync(id, null);

        foreach (var action in new Func<Task>[] { () => Service.ApproveAsync(id, null), () => Service.RejectAsync(id, "changed my mind") })
        {
            var ex = await Assert.ThrowsAsync<BusinessRuleException>(action);
            Assert.Equal("not_pending", ex.Code);
        }
    }

    [Fact]
    public async Task HR_can_never_decide_their_own_leave_but_an_Admin_can()
    {
        As(Priya);
        var own = await Service.ApplyAsync(Req(10));

        foreach (var action in new Func<Task>[] { () => Service.ApproveAsync(own.Id, null), () => Service.RejectAsync(own.Id, "not allowed") })
        {
            var ex = await Assert.ThrowsAsync<ForbiddenException>(action);
            Assert.Equal("own_leave", ex.Code);
        }

        As(Admin);
        Assert.Equal(LeaveStatus.Approved, (await Service.ApproveAsync(own.Id, null)).Status);
    }

    [Fact]
    public async Task Another_HR_can_approve_an_HR_colleagues_leave()
    {
        var second = AddPerson("EMP0003", "Meera", "Iyer", Pms.Domain.Common.Roles.HR);
        As(Priya);
        var own = await Service.ApplyAsync(Req(10));
        As(second);
        Assert.Equal(LeaveStatus.Approved, (await Service.ApproveAsync(own.Id, null)).Status);
    }

    [Fact]
    public async Task Approval_counts_the_days_again_against_todays_calendar()
    {
        var id = await PendingAsync(10, 11);          // 2 days when applied
        AddHoliday(D(11));                             // HR adds a holiday afterwards
        As(Priya);

        Assert.Equal(1m, (await Service.ApproveAsync(id, null)).TotalDays);
    }

    [Fact]
    public async Task A_request_that_has_become_all_holiday_cannot_be_approved()
    {
        var id = await PendingAsync(10, null);
        AddHoliday(D(10));
        As(Priya);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApproveAsync(id, null));
        Assert.Equal("no_working_days", ex.Code);
        Assert.Equal(LeaveStatus.Pending, (await Db.LeaveRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task Approval_is_refused_if_it_would_exceed_a_quota_lowered_in_the_meantime()
    {
        var id = await PendingAsync(10, 11);
        (await Db.LeaveTypes.FindAsync(CasualId))!.AnnualQuota = 1;
        await Db.SaveChangesAsync();
        As(Priya);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApproveAsync(id, null));
        Assert.Equal("insufficient_balance", ex.Code);
    }

    [Fact]
    public async Task Approving_an_unknown_request_is_not_found()
    {
        As(Priya);
        await Assert.ThrowsAsync<NotFoundException>(() => Service.ApproveAsync(999, null));
    }

    // ---------- reject ----------

    [Fact]
    public async Task Rejecting_needs_a_comment_and_tells_the_employee_why()
    {
        var id = await PendingAsync();
        As(Priya);

        foreach (var blank in new[] { "", "  ", "ok" })
        {
            var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.RejectAsync(id, blank));
            Assert.Contains("comment", ex.Errors.Keys);
        }

        var rejected = await Service.RejectAsync(id, "project   deadline");
        Assert.Equal(LeaveStatus.Rejected, rejected.Status);
        Assert.Equal("project deadline", rejected.ReviewComment);
        var note = await Db.Notifications.SingleAsync();
        Assert.Equal("Your leave for 10–11 Nov was rejected: project deadline", note.Message);
        Assert.Equal(NotificationType.LeaveRejected, note.Type);
    }

    [Fact]
    public async Task Rejecting_returns_the_days()
    {
        var id = await PendingAsync();
        As(Priya);
        await Service.RejectAsync(id, "project deadline");
        As(Rahul);
        Assert.Equal(12m, (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId).Available);
    }

    [Fact]
    public async Task A_very_long_comment_never_breaks_the_notification()
    {
        var id = await PendingAsync();
        As(Priya);
        await Service.RejectAsync(id, new string('x', 500));
        Assert.True((await Db.Notifications.SingleAsync()).Message.Length <= 500);
    }

    // ---------- revoke ----------

    [Fact]
    public async Task Revoking_future_approved_leave_cancels_it_and_returns_the_days()
    {
        var id = await PendingAsync(20, 20);
        As(Priya);
        await Service.ApproveAsync(id, null);
        Db.Notifications.RemoveRange(Db.Notifications);
        await Db.SaveChangesAsync();

        var revoked = await Service.RevokeAsync(id, null);

        Assert.Equal(LeaveStatus.Cancelled, revoked.Status);
        var note = await Db.Notifications.SingleAsync();
        Assert.Equal("Your approved leave for 20 Nov was cancelled by HR", note.Message);
        Assert.Equal(NotificationType.LeaveCancelledByHr, note.Type);
        As(Rahul);
        Assert.Equal(12m, (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId).Available);
    }

    [Fact]
    public async Task A_revoke_comment_is_added_to_the_message()
    {
        var id = await PendingAsync(20, 20);
        As(Priya);
        await Service.ApproveAsync(id, null);
        await Service.RevokeAsync(id, "client visit moved to that day");
        var last = await Db.Notifications.OrderByDescending(n => n.Id).FirstAsync();
        Assert.Equal("Your approved leave for 20 Nov was cancelled by HR: client visit moved to that day", last.Message);
    }

    [Fact]
    public async Task Leave_that_has_started_or_is_over_cannot_be_revoked()
    {
        var today = AddLeave(Rahul, D(3), D(4));         // starts today
        var past = AddLeave(Rahul, D(2, 10), D(3, 10));
        As(Priya);
        foreach (var id in new[] { today.Id, past.Id })
        {
            var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.RevokeAsync(id, null));
            Assert.Equal("leave_started", ex.Code);
        }
    }

    [Fact]
    public async Task Only_approved_leave_can_be_revoked()
    {
        var id = await PendingAsync(20, 20);
        As(Priya);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.RevokeAsync(id, null));
        Assert.Equal("not_approved", ex.Code);
    }

    [Fact]
    public async Task HR_cannot_revoke_their_own_leave()
    {
        As(Priya);
        var own = await Service.ApplyAsync(Req(20));
        As(Admin);
        await Service.ApproveAsync(own.Id, null);
        As(Priya);
        await Assert.ThrowsAsync<ForbiddenException>(() => Service.RevokeAsync(own.Id, null));
    }

    // ---------- links to attendance ----------

    [Fact]
    public async Task Approved_leave_shows_as_On_Leave_in_the_timesheet_and_goes_away_when_revoked()
    {
        var id = await PendingAsync(10, 10);
        As(Priya);
        await Service.ApproveAsync(id, null);
        Clock.SetIst(2026, 11, 12, 9, 0);   // after the leave day, so the attendance sheet can show it
        var attendance = new AttendanceService(Db, Caller, new WorkSettingsProvider(Db), new NotificationPublisher(Db), Clock, NullLogger<AttendanceService>.Instance);

        As(Rahul);
        Assert.Equal(AttendanceStatus.OnLeave, (await attendance.GetMyTimesheetAsync("2026-11")).Rows.Single(r => r.Date == D(10)).Status);

        Clock.SetIst(2026, 11, 3, 15, 0);   // revoke while the leave is still in the future
        As(Priya);
        await Service.RevokeAsync(id, null);
        Clock.SetIst(2026, 11, 12, 9, 0);
        As(Rahul);
        Assert.Equal(AttendanceStatus.Absent, (await attendance.GetMyTimesheetAsync("2026-11")).Rows.Single(r => r.Date == D(10)).Status);
    }

    [Fact]
    public async Task Pending_leave_does_not_show_as_On_Leave_yet()
    {
        await PendingAsync(10, 10);
        Clock.SetIst(2026, 11, 12, 9, 0);
        var attendance = new AttendanceService(Db, Caller, new WorkSettingsProvider(Db), new NotificationPublisher(Db), Clock, NullLogger<AttendanceService>.Instance);
        As(Rahul);
        Assert.Equal(AttendanceStatus.Absent, (await attendance.GetMyTimesheetAsync("2026-11")).Rows.Single(r => r.Date == D(10)).Status);
    }
}
