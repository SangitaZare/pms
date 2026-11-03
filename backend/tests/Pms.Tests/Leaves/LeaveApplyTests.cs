using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Leaves;
using Pms.Domain.Enums;

namespace Pms.Tests.Leaves;

public class LeaveApplyTests : LeaveTestBase
{
    // ---------- the happy path ----------

    [Fact]
    public async Task Applying_creates_a_pending_request_with_the_working_day_count()
    {
        var leave = await ApplyAsRahulAsync(10, 11);

        Assert.Equal(LeaveStatus.Pending, leave.Status);
        Assert.Equal(2m, leave.TotalDays);
        Assert.Equal("Rahul Patil", leave.EmployeeName);
        Assert.Equal("Casual Leave", leave.LeaveType);
        Assert.True(leave.CanCancel);
        Assert.False(leave.CanRevoke);
        Assert.Null(leave.ReviewedBy);
    }

    [Fact]
    public async Task All_HR_are_told_with_the_spec_wording_but_not_the_applicant_or_an_Admin()
    {
        await ApplyAsRahulAsync(10, 11);

        var note = await Db.Notifications.SingleAsync();
        Assert.Equal(Priya.Id, note.RecipientEmployeeId);
        Assert.Equal("Rahul Patil applied for 2 days Casual Leave (10–11 Nov)", note.Message);
        Assert.Equal(NotificationType.LeaveApplied, note.Type);
        Assert.Equal("/hr/leaves", note.Link);
    }

    [Fact]
    public async Task A_half_day_application_reads_naturally()
    {
        As(Rahul);
        await Service.ApplyAsync(Req(10, half: true, session: HalfDaySession.SecondHalf));
        Assert.Equal("Rahul Patil applied for half day Casual Leave (10 Nov)", (await Db.Notifications.SingleAsync()).Message);
    }

    [Fact]
    public async Task When_HR_applies_the_other_approvers_are_told_and_never_themselves()
    {
        var second = AddPerson("EMP0003", "Meera", "Iyer", Pms.Domain.Common.Roles.HR);
        As(Priya);
        await Service.ApplyAsync(Req(10, 11));

        var recipients = (await Db.Notifications.ToListAsync()).Select(n => n.RecipientEmployeeId).OrderBy(i => i).ToList();
        Assert.Equal(new[] { Admin.Id, second.Id }.OrderBy(i => i), recipients); // another HR and the Admin, not Priya
    }

    [Fact]
    public async Task A_lone_HR_person_can_still_get_their_leave_approved_because_the_Admin_is_told()
    {
        As(Priya);
        await Service.ApplyAsync(Req(10));
        Assert.Equal(Admin.Id, (await Db.Notifications.SingleAsync()).RecipientEmployeeId);
    }

    [Fact]
    public async Task The_reason_is_trimmed()
    {
        As(Rahul);
        var leave = await Service.ApplyAsync(Req(10, reason: "   Family function next week   "));
        Assert.Equal("Family function next week", leave.Reason);
    }

    // ---------- counting days ----------

    [Fact]
    public async Task Friday_to_Monday_is_two_days_as_in_the_spec()
    {
        var leave = await ApplyAsRahulAsync(6, 9);
        Assert.Equal(2m, leave.TotalDays);
    }

    [Fact]
    public async Task Company_holidays_are_skipped()
    {
        AddHoliday(D(11));
        var leave = await ApplyAsRahulAsync(10, 12);
        Assert.Equal(2m, leave.TotalDays);   // Tue + Thu
    }

    [Fact]
    public async Task A_request_covering_only_a_weekend_is_refused()
    {
        As(Rahul);
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(7, 8)));
        Assert.Contains("fromDate", ex.Errors.Keys);
    }

    [Fact]
    public async Task A_request_covering_only_a_holiday_is_refused()
    {
        AddHoliday(D(10));
        As(Rahul);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(10)));
    }

    [Fact]
    public async Task A_half_day_counts_half_and_cannot_fall_on_a_weekend()
    {
        As(Rahul);
        Assert.Equal(0.5m, (await Service.ApplyAsync(Req(10, half: true))).TotalDays);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(7, half: true)));
    }

    [Fact]
    public async Task Earned_Leave_cannot_be_a_half_day()
    {
        As(Rahul);
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(10, type: EarnedId, half: true)));
        Assert.Contains("isHalfDay", ex.Errors.Keys);
    }

    // ---------- dates ----------

    [Fact]
    public async Task Today_is_allowed_but_past_dates_are_not_for_Casual_Leave()
    {
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(3)));                       // today
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(2)));
        Assert.Contains("fromDate", ex.Errors.Keys);
    }

    [Theory]
    [InlineData(27, true)]    // 7 days back: allowed
    [InlineData(26, false)]   // 8 days back: too far
    public async Task Sick_Leave_can_go_back_up_to_7_days(int octoberDay, bool allowed)
    {
        As(Rahul);
        var request = Req(octoberDay, type: SickId, month: 10, toMonth: 10);
        if (allowed)
            Assert.NotNull(await Service.ApplyAsync(request));
        else
        {
            var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(request));
            Assert.Contains("7 days back", ex.Errors["fromDate"][0]);
        }
    }

    [Fact]
    public async Task Unpaid_and_Earned_Leave_cannot_be_back_dated()
    {
        As(Rahul);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(2, type: UnpaidId)));
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(2, type: EarnedId)));
    }

    [Fact]
    public async Task A_single_request_covers_at_most_30_working_days()
    {
        As(Rahul);
        var thirty = await Service.ApplyAsync(Req(4, 15, UnpaidId, toMonth: 12)); // 4 Nov to 15 Dec = 30 working days
        Assert.Equal(30m, thirty.TotalDays);

        As(Sneha);
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(4, 16, UnpaidId, toMonth: 12)));
        Assert.Contains("toDate", ex.Errors.Keys);
    }

    [Fact]
    public async Task Leave_cannot_span_two_calendar_years()
    {
        As(Rahul);
        var request = new ApplyLeaveRequest(UnpaidId, new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 4), false, null, "Year end trip with family");
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(request));
        Assert.Contains("calendar years", ex.Errors["toDate"][0]);
    }

    [Fact]
    public async Task Leave_cannot_start_before_the_joining_date()
    {
        var newcomer = AddPerson("EMP0050", "Aisha", "Khan", Pms.Domain.Common.Roles.Employee, joined: D(10));
        As(newcomer);
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(9)));
        Assert.Contains("fromDate", ex.Errors.Keys);
        Assert.NotNull(await Service.ApplyAsync(Req(10)));
    }

    [Fact]
    public async Task Leave_cannot_start_more_than_a_year_ahead()
    {
        As(Rahul);
        var request = new ApplyLeaveRequest(UnpaidId, new DateOnly(2028, 1, 10), new DateOnly(2028, 1, 10), false, null, "Planning very far ahead");
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(request));
    }

    [Fact]
    public async Task Unknown_and_inactive_leave_types_are_refused()
    {
        As(Rahul);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(10, type: 999)));

        (await Db.LeaveTypes.FindAsync(CasualId))!.IsActive = false;
        await Db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(10)));
    }

    [Fact]
    public async Task An_inactive_employee_cannot_apply()
    {
        Rahul.IsActive = false;
        await Db.SaveChangesAsync();
        As(Rahul);
        await Assert.ThrowsAsync<ForbiddenException>(() => Service.ApplyAsync(Req(10)));
    }

    // ---------- overlap ----------

    [Theory]
    [InlineData(LeaveStatus.Pending)]
    [InlineData(LeaveStatus.Approved)]
    public async Task Overlapping_a_pending_or_approved_request_is_refused(LeaveStatus status)
    {
        AddLeave(Rahul, D(10), D(12), status: status);
        As(Rahul);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(12, 13)));   // shares the 12th
        Assert.Equal("leave_overlap", ex.Code);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(11)));                // inside it
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(9, 16)));             // around it
    }

    [Theory]
    [InlineData(LeaveStatus.Rejected)]
    [InlineData(LeaveStatus.Cancelled)]
    public async Task Rejected_and_cancelled_requests_free_the_dates(LeaveStatus status)
    {
        AddLeave(Rahul, D(10), D(12), status: status);
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(10, 12)));
    }

    [Fact]
    public async Task Neighbouring_days_do_not_overlap_and_other_people_do_not_matter()
    {
        AddLeave(Rahul, D(10), D(11));
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(12)));
        Assert.NotNull(await Service.ApplyAsync(Req(9)));

        As(Sneha);
        Assert.NotNull(await Service.ApplyAsync(Req(10, 11)));
    }

    [Fact]
    public async Task Sharing_only_a_weekend_is_not_an_overlap()
    {
        AddLeave(Rahul, D(5), D(7));   // Thu to Sat: working days Thu, Fri
        As(Rahul);
        var next = await Service.ApplyAsync(Req(7, 9));   // Sat to Mon: working day Mon only
        Assert.Equal(1m, next.TotalDays);
    }

    [Fact]
    public async Task The_two_halves_of_one_day_can_be_taken_separately_but_not_the_same_half_twice()
    {
        As(Rahul);
        await Service.ApplyAsync(Req(10, half: true, session: HalfDaySession.FirstHalf));
        Assert.NotNull(await Service.ApplyAsync(Req(10, half: true, session: HalfDaySession.SecondHalf)));

        As(Sneha);
        await Service.ApplyAsync(Req(10, half: true, session: HalfDaySession.FirstHalf));
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(10, half: true, session: HalfDaySession.FirstHalf)));
    }

    [Fact]
    public async Task A_half_day_cannot_sit_inside_a_full_day_leave()
    {
        AddLeave(Rahul, D(10), D(10));
        As(Rahul);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(10, half: true, session: HalfDaySession.SecondHalf)));
    }

    // ---------- balance ----------

    [Fact]
    public async Task Approved_days_use_up_the_balance()
    {
        AddLeave(Rahul, D(4), D(17), days: 10);   // 10 approved of 12
        As(Rahul);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(18, 20)));   // needs 3
        Assert.Equal("insufficient_balance", ex.Code);
        Assert.Equal("Not enough Casual Leave balance. You have 2 days available and this request needs 3 days.", ex.Message);
        Assert.NotNull(await Service.ApplyAsync(Req(18, 19)));                                             // needs 2: exactly enough
    }

    [Fact]
    public async Task Pending_days_are_set_aside_too()
    {
        AddLeave(Rahul, D(4), D(17), status: LeaveStatus.Pending, days: 11);
        As(Rahul);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(18, 19)));
        Assert.NotNull(await Service.ApplyAsync(Req(18)));
    }

    [Theory]
    [InlineData(LeaveStatus.Rejected)]
    [InlineData(LeaveStatus.Cancelled)]
    public async Task Rejected_and_cancelled_days_come_back(LeaveStatus status)
    {
        AddLeave(Rahul, D(4), D(17), status: status, days: 12);
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(18, 20)));
    }

    [Fact]
    public async Task Exactly_the_whole_quota_is_fine_and_one_more_is_not()
    {
        As(Rahul);
        Assert.Equal(12m, (await Service.ApplyAsync(Req(4, 19))).TotalDays);   // 4-19 Nov: 12 working days
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ApplyAsync(Req(20)));
    }

    [Fact]
    public async Task Unpaid_Leave_has_no_limit()
    {
        AddLeave(Rahul, D(4), D(17), typeId: UnpaidId, days: 500);
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(18, 20, UnpaidId)));
    }

    [Fact]
    public async Task Each_leave_type_and_each_year_has_its_own_balance()
    {
        AddLeave(Rahul, D(4), D(17), days: 12);                                                    // Casual used up
        AddLeave(Rahul, new DateOnly(2025, 3, 10), new DateOnly(2025, 3, 21), days: 12);           // last year's Casual
        As(Rahul);

        Assert.NotNull(await Service.ApplyAsync(Req(18, 20, SickId)));                              // Sick untouched
        var jan = new ApplyLeaveRequest(CasualId, new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 7), false, null, "New year plans with family");
        Assert.NotNull(await Service.ApplyAsync(jan));                                              // a new year, a new quota
    }

    [Fact]
    public async Task Two_applications_in_the_same_year_count_against_the_same_quota_but_other_people_do_not()
    {
        AddLeave(Sneha, D(4), D(17), days: 12);
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(18, 20)));
    }

    // ---------- cancelling ----------

    [Fact]
    public async Task Cancelling_a_pending_request_frees_the_days_and_tells_HR()
    {
        var leave = await ApplyAsRahulAsync(10, 11);
        Db.Notifications.RemoveRange(Db.Notifications);
        await Db.SaveChangesAsync();

        var cancelled = await Service.CancelAsync(leave.Id);

        Assert.Equal(LeaveStatus.Cancelled, cancelled.Status);
        Assert.False(cancelled.CanCancel);
        var note = await Db.Notifications.SingleAsync();
        Assert.Equal(Priya.Id, note.RecipientEmployeeId);
        Assert.Equal("Rahul Patil cancelled their leave for 10–11 Nov", note.Message);
        Assert.Equal(NotificationType.LeaveCancelledByEmployee, note.Type);

        var balance = (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId);
        Assert.Equal(0m, balance.Pending);
        Assert.Equal(12m, balance.Available);
    }

    [Fact]
    public async Task Only_pending_requests_can_be_cancelled_by_the_employee()
    {
        var approved = AddLeave(Rahul, D(10), D(11));
        As(Rahul);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CancelAsync(approved.Id));
        Assert.Equal("not_pending", ex.Code);

        var leave = await Service.ApplyAsync(Req(18));
        await Service.CancelAsync(leave.Id);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CancelAsync(leave.Id)); // already cancelled
    }

    [Fact]
    public async Task Nobody_can_cancel_someone_elses_request()
    {
        var leave = await ApplyAsRahulAsync(10);
        As(Sneha);
        await Assert.ThrowsAsync<ForbiddenException>(() => Service.CancelAsync(leave.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => Service.CancelAsync(9999));
    }
}
