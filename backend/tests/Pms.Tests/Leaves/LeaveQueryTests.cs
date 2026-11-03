using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Leaves;
using Pms.Domain.Enums;

namespace Pms.Tests.Leaves;

public class LeaveQueryTests : LeaveTestBase
{
    // ---------- balance ----------

    [Fact]
    public async Task Balance_shows_each_active_type_with_quota_used_pending_and_available()
    {
        AddLeave(Rahul, D(4), D(5), days: 2);                                       // approved
        AddLeave(Rahul, D(10), D(11), status: LeaveStatus.Pending, days: 2);        // pending
        AddLeave(Rahul, D(17), D(17), status: LeaveStatus.Rejected, days: 1);       // ignored
        As(Rahul);

        var result = await Service.GetBalanceAsync(null);

        Assert.Equal(2026, result.Year);
        Assert.Equal(new[] { "Casual Leave", "Sick Leave", "Earned Leave", "Unpaid Leave" }, result.Balances.Select(b => b.LeaveType).ToArray());
        var casual = result.Balances[0];
        Assert.Equal((12m, 2m, 2m, 8m), (casual.Quota!.Value, casual.Used, casual.Pending, casual.Available!.Value));
        Assert.Equal(6m, result.Balances[1].Available);    // Sick untouched
    }

    [Fact]
    public async Task Unpaid_Leave_shows_days_used_but_no_limit()
    {
        AddLeave(Rahul, D(4), D(5), typeId: UnpaidId, days: 2);
        As(Rahul);
        var unpaid = (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == UnpaidId);
        Assert.Null(unpaid.Quota);
        Assert.Null(unpaid.Available);
        Assert.Equal(2m, unpaid.Used);
        Assert.False(unpaid.IsPaid);
    }

    [Fact]
    public async Task Balance_can_be_read_for_another_year_and_inactive_types_are_hidden()
    {
        AddLeave(Rahul, new DateOnly(2025, 3, 10), new DateOnly(2025, 3, 11), days: 2);
        (await Db.LeaveTypes.FindAsync(EarnedId))!.IsActive = false;
        await Db.SaveChangesAsync();
        As(Rahul);

        var last = await Service.GetBalanceAsync(2025);
        Assert.Equal(2025, last.Year);
        Assert.Equal(2m, last.Balances.Single(b => b.LeaveTypeId == CasualId).Used);
        Assert.DoesNotContain(last.Balances, b => b.LeaveTypeId == EarnedId);
        Assert.Equal(0m, (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId).Used);
    }

    [Theory]
    [InlineData(1999)]
    [InlineData(2101)]
    public async Task An_absurd_year_is_a_validation_error(int year)
    {
        As(Rahul);
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.GetBalanceAsync(year));
        Assert.Contains("year", ex.Errors.Keys);
    }

    // ---------- calculate ----------

    [Fact]
    public async Task Calculate_counts_working_days_and_what_was_skipped()
    {
        AddHoliday(D(11));
        As(Rahul);
        var calc = await Service.CalculateAsync(new CalculateLeaveRequest(D(6), D(12)));   // Fri to Thu

        Assert.Equal(4m, calc.WorkingDays);   // Fri, Mon, Tue, Thu
        Assert.Equal(3, calc.SkippedDays);    // Sat, Sun, holiday on Wed
    }

    [Fact]
    public async Task Calculate_handles_half_days_and_weekends()
    {
        As(Rahul);
        Assert.Equal(0.5m, (await Service.CalculateAsync(new CalculateLeaveRequest(D(10), D(10), HalfDay: true))).WorkingDays);
        var weekend = await Service.CalculateAsync(new CalculateLeaveRequest(D(7), D(7), HalfDay: true));
        Assert.Equal(0m, weekend.WorkingDays);
        Assert.Equal(1, weekend.SkippedDays);
    }

    [Fact]
    public async Task Calculate_shows_the_balance_after_for_the_form()
    {
        AddLeave(Rahul, D(4), D(5), days: 2);
        As(Rahul);

        var calc = await Service.CalculateAsync(new CalculateLeaveRequest(D(10), D(11), LeaveTypeId: CasualId));
        Assert.Equal((10m, 8m, false), (calc.AvailableBefore!.Value, calc.AvailableAfter!.Value, calc.ExceedsBalance));

        var tooMany = await Service.CalculateAsync(new CalculateLeaveRequest(D(10), D(25), LeaveTypeId: CasualId));
        Assert.True(tooMany.ExceedsBalance);
        Assert.Equal(12m, tooMany.WorkingDays);
    }

    [Fact]
    public async Task Calculate_flags_more_than_30_days_and_has_no_balance_for_unpaid()
    {
        As(Rahul);
        var calc = await Service.CalculateAsync(new CalculateLeaveRequest(D(4), D(16, 12), LeaveTypeId: UnpaidId));
        Assert.True(calc.ExceedsMaxDays);
        Assert.Null(calc.AvailableBefore);
        Assert.False(calc.ExceedsBalance);
    }

    [Fact]
    public async Task Calculate_rejects_an_unknown_type()
    {
        As(Rahul);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.CalculateAsync(new CalculateLeaveRequest(D(10), D(11), LeaveTypeId: 999)));
    }

    // ---------- my requests ----------

    [Fact]
    public async Task My_requests_shows_only_my_own_newest_first_with_the_reviewer()
    {
        var older = AddLeave(Rahul, D(10), D(11), status: LeaveStatus.Approved);
        older.AppliedAtUtc = DateTime.UtcNow.AddDays(-5);
        older.ReviewedByEmployeeId = Priya.Id;
        older.ReviewedAtUtc = DateTime.UtcNow.AddDays(-4);
        var newer = AddLeave(Rahul, D(17), D(17), status: LeaveStatus.Pending);
        newer.AppliedAtUtc = DateTime.UtcNow.AddDays(-1);
        AddLeave(Sneha, D(10), D(10));
        await Db.SaveChangesAsync();

        As(Rahul);
        var mine = await Service.GetMyAsync(null);

        Assert.Equal(new[] { newer.Id, older.Id }, mine.Select(m => m.Id).ToArray());
        Assert.Equal("Priya Shah", mine[1].ReviewedBy);
        Assert.Null(mine[0].ReviewedBy);
        Assert.All(mine, m => Assert.Equal("Rahul Patil", m.EmployeeName));
    }

    [Fact]
    public async Task My_requests_can_be_limited_to_a_year()
    {
        AddLeave(Rahul, new DateOnly(2025, 3, 10), new DateOnly(2025, 3, 10));
        AddLeave(Rahul, D(10), D(10));
        As(Rahul);
        Assert.Single(await Service.GetMyAsync(2026));
        Assert.Equal(2, (await Service.GetMyAsync(null)).Count);
    }

    // ---------- HR list ----------

    private async Task<(int First, int Second, int Third)> SeedQueueAsync()
    {
        var a = AddLeave(Rahul, D(10), D(10), status: LeaveStatus.Pending);
        var b = AddLeave(Sneha, D(11), D(11), status: LeaveStatus.Pending);
        var c = AddLeave(Rahul, D(17), D(17), status: LeaveStatus.Approved);
        a.AppliedAtUtc = DateTime.UtcNow.AddHours(-3);
        b.AppliedAtUtc = DateTime.UtcNow.AddHours(-2);
        c.AppliedAtUtc = DateTime.UtcNow.AddHours(-1);
        c.ReviewedByEmployeeId = Priya.Id;
        await Db.SaveChangesAsync();
        return (a.Id, b.Id, c.Id);
    }

    [Fact]
    public async Task Pending_requests_are_listed_oldest_first_and_everything_else_newest_first()
    {
        var (a, b, c) = await SeedQueueAsync();
        As(Priya);

        var pending = await Service.ListAsync(new LeaveListQuery(LeaveStatus.Pending));
        Assert.Equal(new[] { a, b }, pending.Items.Select(i => i.Id).ToArray());
        Assert.Equal(2, pending.Total);

        var all = await Service.ListAsync(new LeaveListQuery());
        Assert.Equal(new[] { c, b, a }, all.Items.Select(i => i.Id).ToArray());
    }

    [Fact]
    public async Task The_list_filters_by_employee_and_pages()
    {
        await SeedQueueAsync();
        As(Priya);

        var rahul = await Service.ListAsync(new LeaveListQuery(EmployeeId: Rahul.Id));
        Assert.Equal(2, rahul.Total);
        Assert.All(rahul.Items, i => Assert.Equal("EMP0014", i.EmployeeCode));

        var page = await Service.ListAsync(new LeaveListQuery(PageSize: 2, Page: 2));
        Assert.Single(page.Items);
        Assert.Equal(3, page.Total);
    }

    [Fact]
    public async Task The_list_tells_each_viewer_what_they_can_do()
    {
        var (a, _, c) = await SeedQueueAsync();

        As(Priya);
        var seenByHr = (await Service.ListAsync(new LeaveListQuery())).Items;
        Assert.True(seenByHr.Single(i => i.Id == c).CanRevoke);       // approved and in the future
        Assert.False(seenByHr.Single(i => i.Id == a).CanRevoke);      // pending, nothing to revoke
        Assert.All(seenByHr, i => Assert.False(i.CanCancel));         // HR did not apply for any of these

        As(Rahul);
        Assert.True((await Service.GetMyAsync(null)).Single(i => i.Id == a).CanCancel);
        Assert.False((await Service.GetMyAsync(null)).Single(i => i.Id == c).CanCancel);
        Assert.False((await Service.GetMyAsync(null)).Single(i => i.Id == c).CanRevoke);   // your own is never yours to revoke
    }

    // ---------- leave types ----------

    [Fact]
    public async Task Everyone_sees_active_types_and_Admin_sees_all()
    {
        (await Db.LeaveTypes.FindAsync(EarnedId))!.IsActive = false;
        await Db.SaveChangesAsync();

        Assert.Equal(3, (await Service.GetTypesAsync(includeInactive: false)).Count);
        Assert.Equal(4, (await Service.GetTypesAsync(includeInactive: true)).Count);
    }

    [Fact]
    public async Task Admin_changes_the_quota_and_balances_follow_immediately()
    {
        As(Admin);
        var updated = await Service.UpdateTypeAsync(CasualId, new UpdateLeaveTypeRequest("Casual Leave", 15, true, true, 0, true));
        Assert.Equal(15m, updated.AnnualQuota);

        As(Rahul);
        Assert.Equal(15m, (await Service.GetBalanceAsync(null)).Balances.Single(b => b.LeaveTypeId == CasualId).Available);
    }

    [Fact]
    public async Task An_unpaid_type_never_keeps_a_quota()
    {
        var updated = await Service.UpdateTypeAsync(UnpaidId, new UpdateLeaveTypeRequest("Unpaid Leave", 99, false, true, 0, true));
        Assert.Null(updated.AnnualQuota);
    }

    [Fact]
    public async Task Admin_can_change_the_back_dating_and_half_day_rules()
    {
        await Service.UpdateTypeAsync(CasualId, new UpdateLeaveTypeRequest("Casual Leave", 12, true, false, 3, true));
        As(Rahul);
        Assert.NotNull(await Service.ApplyAsync(Req(2)));                                                  // now 3 days back is fine
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(10, half: true))); // and half days are off
    }

    [Fact]
    public async Task A_deactivated_type_keeps_its_history_but_takes_no_new_requests()
    {
        var existing = AddLeave(Rahul, D(10), D(10), typeId: EarnedId);
        await Service.UpdateTypeAsync(EarnedId, new UpdateLeaveTypeRequest("Earned Leave", 12, true, false, 0, false));

        As(Rahul);
        Assert.Contains(await Service.GetMyAsync(null), m => m.Id == existing.Id);
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.ApplyAsync(Req(17, type: EarnedId)));
    }

    [Fact]
    public async Task Leave_type_names_must_be_unique_ignoring_case_and_the_type_must_exist()
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() =>
            Service.UpdateTypeAsync(CasualId, new UpdateLeaveTypeRequest("  sick   LEAVE ", 12, true, true, 0, true)));
        Assert.Contains("name", ex.Errors.Keys);
        await Assert.ThrowsAsync<NotFoundException>(() => Service.UpdateTypeAsync(999, new UpdateLeaveTypeRequest("Other", 1, true, true, 0, true)));
        Assert.NotNull(await Service.UpdateTypeAsync(CasualId, new UpdateLeaveTypeRequest("Casual Leave", 12, true, true, 0, true))); // keeping its own name is fine
    }

    // ---------- validators ----------

    private readonly ApplyLeaveRequestValidator _apply = new();

    private ApplyLeaveRequest Valid() => Req(10, 11);

    [Fact]
    public void A_complete_application_is_valid() => _apply.TestValidate(Valid()).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Dates_are_required_and_ordered()
    {
        _apply.TestValidate(Valid() with { FromDate = default }).ShouldHaveValidationErrorFor(x => x.FromDate);
        _apply.TestValidate(Valid() with { ToDate = default }).ShouldHaveValidationErrorFor(x => x.ToDate);
        _apply.TestValidate(Valid() with { FromDate = D(12), ToDate = D(10) }).ShouldHaveValidationErrorFor(x => x.ToDate);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("         ", false)]
    [InlineData("too short", false)]            // 9 characters
    [InlineData("ten chars.", true)]            // exactly 10
    public void The_reason_needs_at_least_10_characters(string reason, bool ok)
    {
        var result = _apply.TestValidate(Valid() with { Reason = reason });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Reason);
        else result.ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void The_reason_has_a_maximum_of_500()
    {
        _apply.TestValidate(Valid() with { Reason = new string('a', 500) }).ShouldNotHaveValidationErrorFor(x => x.Reason);
        _apply.TestValidate(Valid() with { Reason = new string('a', 501) }).ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void A_half_day_needs_one_date_and_a_session()
    {
        var half = Req(10, half: true);
        _apply.TestValidate(half).ShouldNotHaveAnyValidationErrors();
        _apply.TestValidate(half with { ToDate = D(11) }).ShouldHaveValidationErrorFor(x => x.ToDate);
        _apply.TestValidate(half with { HalfDaySession = null }).ShouldHaveValidationErrorFor(x => x.HalfDaySession);
        _apply.TestValidate(half with { HalfDaySession = (HalfDaySession)9 }).ShouldHaveValidationErrorFor(x => x.HalfDaySession);
    }

    [Fact]
    public void A_leave_type_must_be_chosen() =>
        _apply.TestValidate(Valid() with { LeaveTypeId = 0 }).ShouldHaveValidationErrorFor(x => x.LeaveTypeId);

    [Fact]
    public void Calculate_limits_the_range()
    {
        var v = new CalculateLeaveRequestValidator();
        v.TestValidate(new CalculateLeaveRequest(D(10), D(11))).ShouldNotHaveAnyValidationErrors();
        v.TestValidate(new CalculateLeaveRequest(D(11), D(10))).ShouldHaveValidationErrorFor(x => x.To);
        v.TestValidate(new CalculateLeaveRequest(D(1), D(1, 12).AddYears(2))).ShouldHaveValidationErrorFor(x => x.To);
        v.TestValidate(new CalculateLeaveRequest(default, D(10))).ShouldHaveValidationErrorFor(x => x.From);
    }

    [Fact]
    public void Leave_type_edits_are_validated()
    {
        var v = new UpdateLeaveTypeRequestValidator();
        var ok = new UpdateLeaveTypeRequest("Casual Leave", 12, true, true, 0, true);
        v.TestValidate(ok).ShouldNotHaveAnyValidationErrors();
        v.TestValidate(ok with { AnnualQuota = null }).ShouldHaveValidationErrorFor(x => x.AnnualQuota);   // paid needs a quota
        v.TestValidate(ok with { AnnualQuota = -1 }).ShouldHaveValidationErrorFor(x => x.AnnualQuota);
        v.TestValidate(ok with { AnnualQuota = 400 }).ShouldHaveValidationErrorFor(x => x.AnnualQuota);
        v.TestValidate(ok with { AnnualQuota = 12.3m }).ShouldHaveValidationErrorFor(x => x.AnnualQuota);
        v.TestValidate(ok with { AnnualQuota = 7.5m }).ShouldNotHaveValidationErrorFor(x => x.AnnualQuota);
        v.TestValidate(ok with { IsPaid = false, AnnualQuota = null }).ShouldNotHaveValidationErrorFor(x => x.AnnualQuota);
        v.TestValidate(ok with { Name = "x" }).ShouldHaveValidationErrorFor(x => x.Name);
        v.TestValidate(ok with { MaxBackDays = 31 }).ShouldHaveValidationErrorFor(x => x.MaxBackDays);
    }

    [Fact]
    public void The_list_query_is_bounded()
    {
        var v = new LeaveListQueryValidator();
        v.TestValidate(new LeaveListQuery(PageSize: 0)).ShouldHaveValidationErrorFor(x => x.PageSize);
        v.TestValidate(new LeaveListQuery(Page: 0)).ShouldHaveValidationErrorFor(x => x.Page);
        v.TestValidate(new LeaveListQuery(Status: (LeaveStatus)9)).ShouldHaveValidationErrorFor(x => x.Status);
    }
}
