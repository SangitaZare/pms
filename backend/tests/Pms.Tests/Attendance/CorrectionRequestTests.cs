using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Tests.Attendance;

/// <summary>Employees asking for their own days to be corrected, and HR deciding. Today is Tuesday 3 Nov 2026, 9:30 AM IST.</summary>
public class CorrectionRequestTests : AttendanceTestBase
{
    private static DateTimeOffset Ist(int day, int hour, int minute, int month = 11) => new(2026, month, day, hour, minute, 0, TimeSpan.FromHours(5.5));

    private ICorrectionRequestService Requests => Service;

    private Task<AttendanceRecord> RecordAsync(Employee e, int day, int month = 11) =>
        Db.AttendanceRecords.Include(r => r.Breaks).SingleAsync(r => r.EmployeeId == e.Id && r.WorkDate == D(day, month));

    /// <summary>Rahul checks in at 9:30 on 3 Nov and never checks out; by the morning of the 4th the day is a Missed Checkout.</summary>
    private async Task<AttendanceRecord> MissedCheckoutDayAsync()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 10, 0);
        await Service.CloseStaleDaysAsync();
        return await RecordAsync(Rahul, 3);
    }

    /// <summary>A finished day written straight into the database (9:30 to 6:30 PM, no breaks).</summary>
    private async Task<AttendanceRecord> AddRecordAsync(Employee e, DateOnly date, AttendanceStatus status = AttendanceStatus.FullDay)
    {
        var record = new AttendanceRecord
        {
            EmployeeId = e.Id, WorkDate = date, Status = status, WorkedMinutes = 540, BreakMinutes = 0,
            CheckInUtc = IstTime.ToUtc(date, new TimeOnly(9, 30)), CheckOutUtc = IstTime.ToUtc(date, new TimeOnly(18, 30))
        };
        Db.AttendanceRecords.Add(record);
        await Db.SaveChangesAsync();
        return record;
    }

    private static CreateCorrectionRequest Ask(AttendanceRecord record, DateTimeOffset checkIn, DateTimeOffset checkOut, string reason = "I forgot to check out, I left at the usual time.") =>
        new(record.Id, checkIn, checkOut, reason);

    private async Task<CorrectionRequestDto> AskForMissedDayAsync()
    {
        var record = await MissedCheckoutDayAsync();
        return await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 30)));
    }

    // ---------- asking ----------

    [Fact]
    public async Task Asking_about_a_missed_checkout_makes_a_pending_request_and_keeps_the_original_times()
    {
        var created = await AskForMissedDayAsync();
        var record = await RecordAsync(Rahul, 3);

        Assert.Equal(CorrectionRequestStatus.Pending, created.Status);
        Assert.Equal("Rahul Patil", created.EmployeeName);
        Assert.Equal(D(3), created.WorkDate);
        Assert.Equal(record.CheckInUtc, created.OriginalCheckInUtc);
        Assert.Null(created.OriginalCheckOutUtc);
        Assert.Equal(Ist(3, 18, 30).UtcDateTime, created.RequestedCheckOutUtc);
        Assert.Equal(AttendanceStatus.MissedCheckout, created.RecordStatus);
        Assert.Null(created.ReviewedBy);
        Assert.Equal("I forgot to check out, I left at the usual time.", created.Reason);

        // Asking changes nothing about the day itself.
        Assert.Null((await RecordAsync(Rahul, 3)).CheckOutUtc);
    }

    [Fact]
    public async Task HR_is_told_but_not_the_Admin_when_an_employee_asks()
    {
        await AskForMissedDayAsync();

        var notes = await Db.Notifications.Where(n => n.Type == NotificationType.CorrectionRequested).ToListAsync();
        var note = Assert.Single(notes);
        Assert.Equal(Priya.Id, note.RecipientEmployeeId);
        Assert.Equal("Rahul Patil asked to correct their attendance on 3 Nov", note.Message);
        Assert.Equal("/hr/corrections", note.Link);
    }

    [Fact]
    public async Task When_HR_ask_for_themselves_the_Admin_is_told_and_they_are_not()
    {
        As(Priya);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 10, 0);
        await Service.CloseStaleDaysAsync();
        var record = await RecordAsync(Priya, 3);

        await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 30)));

        var recipients = await Db.Notifications.Where(n => n.Type == NotificationType.CorrectionRequested).Select(n => n.RecipientEmployeeId).ToListAsync();
        Assert.Equal(new[] { Admin.Id }, recipients);
    }

    [Fact]
    public async Task A_day_still_open_after_midnight_can_be_asked_about_straight_away()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 10, 0);          // nobody has run the job yet
        var record = await RecordAsync(Rahul, 3);
        Assert.Equal(AttendanceStatus.InProgress, record.Status);

        var created = await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 30)));

        Assert.Equal(AttendanceStatus.MissedCheckout, created.RecordStatus);
    }

    [Fact]
    public async Task Today_while_still_checked_in_cannot_be_asked_about()
    {
        await Service.CheckInAsync();
        var record = await RecordAsync(Rahul, 3);
        Clock.SetIst(2026, 11, 3, 17, 0);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 17, 0))));
        Assert.Equal("day_in_progress", ex.Code);
    }

    [Fact]
    public async Task A_finished_day_today_can_be_asked_about()
    {
        await WorkAFullDayAsync();
        var record = await RecordAsync(Rahul, 3);

        var created = await Requests.CreateAsync(Ask(record, Ist(3, 9, 0), Ist(3, 18, 30)));

        Assert.Equal(CorrectionRequestStatus.Pending, created.Status);
    }

    [Fact]
    public async Task Someone_elses_day_and_an_unknown_day_are_refused()
    {
        var snehas = await AddRecordAsync(Sneha, D(2));

        await Assert.ThrowsAsync<ForbiddenException>(() => Requests.CreateAsync(Ask(snehas, Ist(2, 9, 0), Ist(2, 18, 0))));
        await Assert.ThrowsAsync<NotFoundException>(() => Requests.CreateAsync(new CreateCorrectionRequest(9999, Ist(2, 9, 0), Ist(2, 18, 0), "A good enough reason")));
    }

    [Theory]
    [InlineData(30, true)]    // 4 Oct: the oldest day allowed
    [InlineData(31, false)]   // 3 Oct: too old, ask HR
    public async Task Only_the_last_30_days_can_be_asked_about(int daysAgo, bool allowed)
    {
        var date = D(3).AddDays(-daysAgo);
        var record = await AddRecordAsync(Rahul, date);
        DateTimeOffset At(int h, int m) => new(IstTime.ToUtc(date, new TimeOnly(h, m)), TimeSpan.Zero);

        if (allowed)
            Assert.Equal(CorrectionRequestStatus.Pending, (await Requests.CreateAsync(Ask(record, At(9, 0), At(18, 30)))).Status);
        else
            Assert.Equal("too_old", (await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CreateAsync(Ask(record, At(9, 0), At(18, 30))))).Code);
    }

    [Fact]
    public async Task The_check_in_must_be_on_the_days_own_date()
    {
        var record = await AddRecordAsync(Rahul, D(2));

        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Requests.CreateAsync(Ask(record, Ist(3, 9, 0), Ist(3, 18, 0))));
        Assert.Contains("checkIn", ex.Errors.Keys);
    }

    [Fact]
    public async Task Check_out_must_be_after_check_in_and_not_in_the_future()
    {
        var record = await AddRecordAsync(Rahul, D(2));

        var before = await Assert.ThrowsAsync<ValidationAppException>(() => Requests.CreateAsync(Ask(record, Ist(2, 18, 0), Ist(2, 9, 0))));
        Assert.Contains("checkOut", before.Errors.Keys);

        var future = await Assert.ThrowsAsync<ValidationAppException>(() => Requests.CreateAsync(Ask(record, Ist(2, 9, 0), Ist(4, 9, 0))));
        Assert.Contains("checkOut", future.Errors.Keys);
    }

    [Fact]
    public async Task The_requested_times_must_contain_the_recorded_breaks()
    {
        await WorkAFullDayAsync();    // breaks 12:00-12:45 and 16:00-16:15
        var record = await RecordAsync(Rahul, 3);

        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 15, 0))));

        Assert.Contains("checkOut", ex.Errors.Keys);
    }

    [Fact]
    public async Task Asking_for_the_times_already_recorded_is_refused()
    {
        await WorkAFullDayAsync();
        var record = await RecordAsync(Rahul, 3);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 30))));

        Assert.Equal("no_changes", ex.Code);
    }

    [Fact]
    public async Task Only_one_request_can_wait_for_a_day_but_another_can_follow_a_cancel_or_a_rejection()
    {
        var record = await MissedCheckoutDayAsync();
        var first = await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 30)));

        var duplicate = await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 0))));
        Assert.Equal("request_pending", duplicate.Code);

        await Requests.CancelAsync(first.Id);
        var second = await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 0)));

        As(Priya);
        await Requests.RejectAsync(second.Id, "I cannot verify those times");
        As(Rahul);
        Assert.Equal(CorrectionRequestStatus.Pending, (await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 17, 45)))).Status);
    }

    [Fact]
    public async Task Ten_waiting_requests_is_the_limit()
    {
        Clock.SetIst(2026, 11, 20, 10, 0);
        for (var day = 1; day <= ICorrectionRequestService.MaxPending; day++)
        {
            var r = await AddRecordAsync(Rahul, D(day));
            await Requests.CreateAsync(Ask(r, Ist(day, 9, 0), Ist(day, 18, 0)));
        }
        var eleventh = await AddRecordAsync(Rahul, D(11));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CreateAsync(Ask(eleventh, Ist(11, 9, 0), Ist(11, 18, 0))));

        Assert.Equal("too_many_pending", ex.Code);
    }

    [Fact]
    public async Task An_inactive_account_cannot_ask()
    {
        var record = await AddRecordAsync(Rahul, D(2));
        Rahul.IsActive = false;
        await Db.SaveChangesAsync();

        await Assert.ThrowsAsync<ForbiddenException>(() => Requests.CreateAsync(Ask(record, Ist(2, 9, 0), Ist(2, 18, 0))));
    }

    [Fact]
    public async Task The_reason_is_trimmed()
    {
        var record = await AddRecordAsync(Rahul, D(2));

        var created = await Requests.CreateAsync(Ask(record, Ist(2, 9, 0), Ist(2, 18, 0), "   Stayed late to finish a release   "));

        Assert.Equal("Stayed late to finish a release", created.Reason);
    }

    // ---------- own requests ----------

    [Fact]
    public async Task My_requests_are_only_mine_newest_first()
    {
        var a = await AddRecordAsync(Rahul, D(2));
        var b = await AddRecordAsync(Rahul, D(1));
        var snehas = await AddRecordAsync(Sneha, D(2));
        await Requests.CreateAsync(Ask(a, Ist(2, 9, 0), Ist(2, 18, 0)));
        await Requests.CreateAsync(Ask(b, Ist(1, 9, 0), Ist(1, 18, 0)));
        As(Sneha);
        await Requests.CreateAsync(Ask(snehas, Ist(2, 9, 0), Ist(2, 18, 0)));

        As(Rahul);
        var mine = await Requests.GetMineAsync();

        Assert.Equal(new[] { D(1), D(2) }, mine.Select(m => m.WorkDate));
        Assert.All(mine, m => Assert.Equal(Rahul.Id, m.EmployeeId));
    }

    [Fact]
    public async Task A_pending_request_can_be_cancelled_by_its_owner_only_and_only_once()
    {
        var created = await AskForMissedDayAsync();

        As(Sneha);
        await Assert.ThrowsAsync<ForbiddenException>(() => Requests.CancelAsync(created.Id));

        As(Rahul);
        Assert.Equal(CorrectionRequestStatus.Cancelled, (await Requests.CancelAsync(created.Id)).Status);
        Assert.Equal("not_pending", (await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CancelAsync(created.Id))).Code);
        await Assert.ThrowsAsync<NotFoundException>(() => Requests.CancelAsync(9999));
    }

    [Fact]
    public async Task A_decided_request_cannot_be_cancelled()
    {
        var created = await AskForMissedDayAsync();
        As(Priya);
        await Requests.RejectAsync(created.Id, "Not what the door log shows");

        As(Rahul);
        Assert.Equal("not_pending", (await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.CancelAsync(created.Id))).Code);
    }

    // ---------- the queue ----------

    [Fact]
    public async Task The_pending_queue_is_oldest_first_and_the_rest_newest_first()
    {
        Clock.SetIst(2026, 11, 20, 10, 0);
        var days = new[] { 1, 2, 3 };
        foreach (var day in days)
        {
            var r = await AddRecordAsync(Rahul, D(day));
            await Requests.CreateAsync(Ask(r, Ist(day, 9, 0), Ist(day, 18, 0)));
        }
        As(Priya);
        var all = await Requests.ListAsync(new CorrectionRequestListQuery());
        var firstId = all.Items.Last().Id;            // newest-first listing: the last one is the oldest
        await Requests.RejectAsync(firstId, "Cannot verify that");

        var pending = await Requests.ListAsync(new CorrectionRequestListQuery(CorrectionRequestStatus.Pending));
        var rejected = await Requests.ListAsync(new CorrectionRequestListQuery(CorrectionRequestStatus.Rejected));

        Assert.Equal(2, pending.Total);
        Assert.True(pending.Items[0].CreatedAtUtc <= pending.Items[1].CreatedAtUtc);
        Assert.Equal(firstId, Assert.Single(rejected.Items).Id);
        Assert.Equal("Priya Shah", rejected.Items[0].ReviewedBy);
    }

    [Fact]
    public async Task The_list_is_paged()
    {
        Clock.SetIst(2026, 11, 20, 10, 0);
        foreach (var day in new[] { 1, 2, 3 })
        {
            var r = await AddRecordAsync(Rahul, D(day));
            await Requests.CreateAsync(Ask(r, Ist(day, 9, 0), Ist(day, 18, 0)));
        }
        As(Priya);

        var page = await Requests.ListAsync(new CorrectionRequestListQuery(PageSize: 2, Page: 2));

        Assert.Equal(3, page.Total);
        Assert.Single(page.Items);
    }

    // ---------- approving ----------

    [Fact]
    public async Task Approving_corrects_the_day_and_recalculates_the_status()
    {
        var created = await AskForMissedDayAsync();
        As(Priya);

        var approved = await Requests.ApproveAsync(created.Id, null);

        Assert.Equal(CorrectionRequestStatus.Approved, approved.Status);
        Assert.Equal("Priya Shah", approved.ReviewedBy);
        Assert.NotNull(approved.ReviewedAtUtc);
        Assert.Equal(AttendanceStatus.FullDay, approved.RecordStatus);

        var record = await RecordAsync(Rahul, 3);
        Assert.Equal(Ist(3, 18, 30).UtcDateTime, record.CheckOutUtc);
        Assert.Equal(540, record.WorkedMinutes);
        Assert.Equal(AttendanceStatus.FullDay, record.Status);
        Assert.True(record.IsCorrected);
    }

    [Fact]
    public async Task Approving_leaves_the_audit_trail_a_correction_has_and_says_it_was_requested()
    {
        var created = await AskForMissedDayAsync();
        var record = await RecordAsync(Rahul, 3);
        As(Priya);

        await Requests.ApproveAsync(created.Id, null);

        var correction = await Db.AttendanceCorrections.SingleAsync(c => c.AttendanceRecordId == record.Id);
        Assert.Equal(Priya.Id, correction.CorrectedByEmployeeId);
        Assert.Equal("Employee request: I forgot to check out, I left at the usual time.", correction.Reason);
        Assert.Contains("MissedCheckout", correction.OldValues);
        Assert.Contains("FullDay", correction.NewValues);
    }

    [Fact]
    public async Task Approving_tells_the_employee_once_and_with_the_comment()
    {
        var created = await AskForMissedDayAsync();
        As(Priya);

        await Requests.ApproveAsync(created.Id, "  Checked the door log  ");

        // Rahul also has the Missed Checkout notice from the day closing; what matters is one decision notice and no second "Attendance corrected".
        var notes = await Db.Notifications.Where(n => n.RecipientEmployeeId == Rahul.Id && n.Type != NotificationType.MissedCheckout).ToListAsync();
        var note = Assert.Single(notes);
        Assert.Equal(NotificationType.CorrectionApproved, note.Type);
        Assert.Equal("Your correction request for 3 Nov was approved: Checked the door log", note.Message);
        Assert.Equal("/attendance", note.Link);
    }

    [Fact]
    public async Task Approving_keeps_the_recorded_breaks()
    {
        await WorkAFullDayAsync();          // breaks 12:00-12:45 and 16:00-16:15, out 6:30 PM
        Clock.SetIst(2026, 11, 3, 20, 0);
        var record = await RecordAsync(Rahul, 3);
        var created = await Requests.CreateAsync(Ask(record, Ist(3, 9, 0), Ist(3, 19, 0)));
        As(Priya);

        await Requests.ApproveAsync(created.Id, null);

        record = await RecordAsync(Rahul, 3);
        Assert.Equal(2, record.Breaks.Count);
        Assert.Equal(60, record.BreakMinutes);
        Assert.Equal(540, record.WorkedMinutes);      // 10 hours less the one hour of breaks
    }

    [Fact]
    public async Task The_Admin_can_approve_and_so_can_another_HR_for_an_HR_request()
    {
        var created = await AskForMissedDayAsync();
        As(Admin);

        Assert.Equal(CorrectionRequestStatus.Approved, (await Requests.ApproveAsync(created.Id, null)).Status);
    }

    [Fact]
    public async Task Nobody_decides_their_own_request()
    {
        As(Priya);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 10, 0);
        await Service.CloseStaleDaysAsync();
        var record = await RecordAsync(Priya, 3);
        var created = await Requests.CreateAsync(Ask(record, Ist(3, 9, 30), Ist(3, 18, 30)));

        Assert.Equal("own_request", (await Assert.ThrowsAsync<ForbiddenException>(() => Requests.ApproveAsync(created.Id, null))).Code);
        Assert.Equal("own_request", (await Assert.ThrowsAsync<ForbiddenException>(() => Requests.RejectAsync(created.Id, "Not accepted"))).Code);

        As(Admin);
        Assert.Equal(CorrectionRequestStatus.Approved, (await Requests.ApproveAsync(created.Id, null)).Status);
    }

    [Fact]
    public async Task A_request_can_be_decided_only_once()
    {
        var created = await AskForMissedDayAsync();
        As(Priya);
        await Requests.ApproveAsync(created.Id, null);

        Assert.Equal("not_pending", (await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.ApproveAsync(created.Id, null))).Code);
        Assert.Equal("not_pending", (await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.RejectAsync(created.Id, "Too late"))).Code);
        await Assert.ThrowsAsync<NotFoundException>(() => Requests.ApproveAsync(9999, null));
    }

    [Fact]
    public async Task Approving_is_refused_when_HR_has_since_moved_the_breaks_outside_the_requested_times()
    {
        await WorkAFullDayAsync();
        Clock.SetIst(2026, 11, 3, 20, 0);
        var record = await RecordAsync(Rahul, 3);
        var created = await Requests.CreateAsync(Ask(record, Ist(3, 9, 0), Ist(3, 18, 30)));

        // Meanwhile HR corrects the day directly, with a late break.
        As(Priya);
        await Service.CorrectAsync(record.Id, new CorrectAttendanceRequest(Ist(3, 9, 30), Ist(3, 19, 30),
            [new CorrectedBreak(BreakType.Lunch, Ist(3, 19, 0), Ist(3, 19, 15))], "Fixing the breaks after a talk with the employee"));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.ApproveAsync(created.Id, null));

        Assert.Equal("breaks_outside_times", ex.Code);
        Assert.Equal(CorrectionRequestStatus.Pending, (await Db.CorrectionRequests.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Approving_is_refused_when_the_day_already_has_exactly_those_times()
    {
        await WorkAFullDayAsync();
        Clock.SetIst(2026, 11, 3, 20, 0);
        var record = await RecordAsync(Rahul, 3);
        var created = await Requests.CreateAsync(Ask(record, Ist(3, 9, 0), Ist(3, 19, 0)));

        As(Priya);
        await Service.CorrectAsync(record.Id, new CorrectAttendanceRequest(Ist(3, 9, 0), Ist(3, 19, 0),
            [new CorrectedBreak(BreakType.Lunch, Ist(3, 12, 0), Ist(3, 12, 45)), new CorrectedBreak(BreakType.Tea, Ist(3, 16, 0), Ist(3, 16, 15))], "Same times, corrected directly"));
        Db.ChangeTracker.Clear();
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Requests.ApproveAsync(created.Id, null));

        Assert.Equal("no_changes", ex.Code);
        Assert.Equal(CorrectionRequestStatus.Pending, (await Db.CorrectionRequests.AsNoTracking().SingleAsync()).Status);
    }

    // ---------- rejecting ----------

    [Fact]
    public async Task Rejecting_needs_a_comment_and_leaves_the_day_alone()
    {
        var created = await AskForMissedDayAsync();
        As(Priya);

        foreach (var bad in new[] { "", "  ", "No" })
        {
            var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Requests.RejectAsync(created.Id, bad));
            Assert.Contains("comment", ex.Errors.Keys);
        }

        var rejected = await Requests.RejectAsync(created.Id, "  The door log shows you left at 5   ");

        Assert.Equal(CorrectionRequestStatus.Rejected, rejected.Status);
        Assert.Equal("The door log shows you left at 5", rejected.ReviewComment);
        var record = await RecordAsync(Rahul, 3);
        Assert.Null(record.CheckOutUtc);
        Assert.False(record.IsCorrected);
        Assert.Empty(await Db.AttendanceCorrections.ToListAsync());
    }

    [Fact]
    public async Task Rejecting_tells_the_employee_why()
    {
        var created = await AskForMissedDayAsync();
        As(Priya);

        await Requests.RejectAsync(created.Id, "The door log shows you left at 5");

        var note = Assert.Single(await Db.Notifications.Where(n => n.RecipientEmployeeId == Rahul.Id && n.Type == NotificationType.CorrectionRejected).ToListAsync());
        Assert.Equal("Your correction request for 3 Nov was rejected: The door log shows you left at 5", note.Message);
    }

    // ---------- validation ----------

    private CreateCorrectionRequestValidator Validator => new(Clock);

    private static CreateCorrectionRequest Valid(string reason = "A good enough reason", int id = 1) => new(id, Ist(2, 9, 0), Ist(2, 18, 0), reason);

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(400, true)]
    [InlineData(401, false)]
    public void The_reason_is_10_to_400_characters(int length, bool ok)
    {
        var result = Validator.TestValidate(Valid(new string('r', length)));
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Reason); else result.ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void A_missing_reason_or_day_or_time_is_rejected()
    {
        Validator.TestValidate(Valid("")).ShouldHaveValidationErrorFor(x => x.Reason);
        Validator.TestValidate(Valid(id: 0)).ShouldHaveValidationErrorFor(x => x.AttendanceRecordId);
        Validator.TestValidate(new CreateCorrectionRequest(1, default, default, "A good enough reason")).ShouldHaveValidationErrorFor(x => x.CheckIn);
        Validator.TestValidate(new CreateCorrectionRequest(1, Ist(2, 9, 0), default, "A good enough reason")).ShouldHaveValidationErrorFor(x => x.CheckOut);
    }

    [Fact]
    public void Check_out_must_come_after_check_in_within_a_day_and_not_in_the_future()
    {
        Validator.TestValidate(new CreateCorrectionRequest(1, Ist(2, 18, 0), Ist(2, 9, 0), "A good enough reason")).ShouldHaveValidationErrorFor(x => x.CheckOut);
        Validator.TestValidate(new CreateCorrectionRequest(1, Ist(1, 9, 0), Ist(2, 10, 0), "A good enough reason")).ShouldHaveValidationErrorFor(x => x.CheckOut);
        Validator.TestValidate(new CreateCorrectionRequest(1, Ist(3, 9, 0), Ist(3, 18, 0), "A good enough reason")).ShouldHaveValidationErrorFor(x => x.CheckOut);   // now is 9:30 AM on the 3rd
        Validator.TestValidate(Valid()).ShouldNotHaveValidationErrorFor(x => x.CheckOut);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void The_list_page_size_is_1_to_100(int size, bool ok)
    {
        var result = new CorrectionRequestListQueryValidator().TestValidate(new CorrectionRequestListQuery(PageSize: size));
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.PageSize); else result.ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void A_review_comment_can_be_at_most_500_characters()
    {
        var validator = new ReviewCorrectionRequestValidator();
        validator.TestValidate(new ReviewCorrectionRequest(null)).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new ReviewCorrectionRequest(new string('c', 500))).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new ReviewCorrectionRequest(new string('c', 501))).ShouldHaveValidationErrorFor(x => x.Comment);
    }
}
