using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Attendance;
using Pms.Application.Common;
using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Tests.Attendance;

public class AttendanceCorrectionTests : AttendanceTestBase
{
    private static DateTimeOffset Ist(int day, int h, int m) =>
        new(IstTime.ToUtc(D(day), new TimeOnly(h, m)), TimeSpan.Zero);

    private static CorrectAttendanceRequest Fix(int day, (int h, int m) inAt, (int h, int m) outAt, string reason = "Forgot to check out, confirmed with manager", params CorrectedBreak[] breaks) =>
        new(Ist(day, inAt.h, inAt.m), Ist(day, outAt.h, outAt.m), breaks, reason);

    /// <summary>Rahul checked in on the 3rd and never checked out; it is now the 4th and the day has closed.</summary>
    private async Task<int> MissedDayAsync()
    {
        await Service.CheckInAsync();                // 9:30 AM
        Clock.SetIst(2026, 11, 4, 9, 0);
        await Service.CloseStaleDaysAsync();
        As(Priya);
        return (await Db.AttendanceRecords.SingleAsync()).Id;
    }

    [Fact]
    public async Task HR_fixes_a_missed_checkout_and_the_status_is_recomputed()
    {
        var id = await MissedDayAsync();

        var detail = await Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30), breaks: [
            new CorrectedBreak(BreakType.Lunch, Ist(3, 13, 0), Ist(3, 13, 45)),
            new CorrectedBreak(BreakType.Tea, Ist(3, 16, 0), Ist(3, 16, 15))]));

        Assert.Equal(AttendanceStatus.FullDay, detail.Status);
        Assert.Equal(480, detail.WorkedMinutes);
        Assert.Equal(60, detail.BreakMinutes);
        Assert.True(detail.IsCorrected);
        Assert.Equal(2, detail.Breaks.Count);
        Assert.Equal(Ist(3, 18, 30).UtcDateTime, detail.CheckOutUtc);
    }

    [Fact]
    public async Task The_old_and_new_values_and_the_reason_are_kept()
    {
        var id = await MissedDayAsync();
        var detail = await Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30), "Forgot to check out, confirmed with manager"));

        var history = Assert.Single(detail.Corrections);
        Assert.Equal("Priya Shah", history.CorrectedBy);
        Assert.Equal("Forgot to check out, confirmed with manager", history.Reason);
        Assert.Equal("MissedCheckout", history.OldValues.GetProperty("status").GetString());
        Assert.Equal(JsonValueKindNull, history.OldValues.GetProperty("checkOutUtc").ValueKind);
        Assert.Equal("FullDay", history.NewValues.GetProperty("status").GetString());
        Assert.Equal(540, history.NewValues.GetProperty("workedMinutes").GetInt32());
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNull = System.Text.Json.JsonValueKind.Null;

    [Fact]
    public async Task Each_correction_adds_to_the_history()
    {
        var id = await MissedDayAsync();
        await Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30)));
        var detail = await Service.CorrectAsync(id, Fix(3, (9, 30), (17, 0)));
        Assert.Equal(2, detail.Corrections.Count);
        Assert.Equal(AttendanceStatus.ShortDay, detail.Status);   // 7h 30m
    }

    [Fact]
    public async Task Fixing_a_missed_checkout_notifies_with_the_spec_example()
    {
        var id = await MissedDayAsync();
        await Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30)));

        var note = await Db.Notifications.SingleAsync(n => n.Type == NotificationType.AttendanceCorrected);
        Assert.Equal(Rahul.Id, note.RecipientEmployeeId);
        Assert.Equal("Your check-out on 3 Nov was corrected to 6:30 PM", note.Message);
    }

    [Fact]
    public async Task Changing_only_the_check_out_of_a_closed_day_reads_like_the_spec_example()
    {
        await WorkAFullDayAsync();                // 9:30 - 6:30 PM
        As(Priya);
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;
        var existing = await Service.GetDetailAsync(id);

        await Service.CorrectAsync(id, new CorrectAttendanceRequest(
            existing.CheckInUtc, Ist(3, 18, 45),
            existing.Breaks.Select(b => new CorrectedBreak(b.Type, b.StartUtc, b.EndUtc!.Value)).ToList(), "Stayed late; manager confirmed"));

        var note = await Db.Notifications.SingleAsync(n => n.Type == NotificationType.AttendanceCorrected);
        Assert.Equal("Your check-out on 3 Nov was corrected to 6:45 PM", note.Message);
    }

    [Fact]
    public async Task Changing_only_a_break_says_the_breaks_were_corrected()
    {
        await WorkAFullDayAsync();
        As(Priya);
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;
        var d = await Service.GetDetailAsync(id);

        await Service.CorrectAsync(id, new CorrectAttendanceRequest(d.CheckInUtc, d.CheckOutUtc!.Value,
            [new CorrectedBreak(BreakType.Lunch, Ist(3, 12, 0), Ist(3, 12, 30))], "Lunch was shorter than recorded"));

        Assert.Equal("Your breaks on 3 Nov were corrected",
            (await Db.Notifications.SingleAsync(n => n.Type == NotificationType.AttendanceCorrected)).Message);
    }

    [Fact]
    public async Task A_correction_that_changes_nothing_is_refused()
    {
        await WorkAFullDayAsync();
        As(Priya);
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;
        var d = await Service.GetDetailAsync(id);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CorrectAsync(id, new CorrectAttendanceRequest(
            d.CheckInUtc, d.CheckOutUtc!.Value, d.Breaks.Select(b => new CorrectedBreak(b.Type, b.StartUtc, b.EndUtc!.Value)).ToList(), "No actual change here")));
        Assert.Equal("no_changes", ex.Code);
        Assert.Empty(await Db.AttendanceCorrections.ToListAsync());
        Assert.False((await Db.AttendanceRecords.SingleAsync()).IsCorrected);
    }

    [Fact]
    public async Task HR_cannot_correct_their_own_attendance()
    {
        As(Priya);
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 9, 0);
        await Service.CloseStaleDaysAsync();
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;

        var ex = await Assert.ThrowsAsync<ForbiddenException>(() => Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30))));
        Assert.Contains("own attendance", ex.Message);
    }

    [Fact]
    public async Task Admin_can_correct_an_employee_day()
    {
        var id = await MissedDayAsync();
        As(Admin);
        var detail = await Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30)));
        Assert.Equal("System Admin", detail.Corrections.Single().CorrectedBy);
    }

    [Fact]
    public async Task Todays_running_day_cannot_be_corrected_yet()
    {
        await Service.CheckInAsync();
        As(Priya);
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;
        Clock.SetIst(2026, 11, 3, 18, 0);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.CorrectAsync(id, Fix(3, (9, 30), (17, 0))));
        Assert.Equal("day_in_progress", ex.Code);
    }

    [Fact]
    public async Task A_stale_open_day_can_be_corrected_without_waiting_for_the_job()
    {
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 4, 9, 0);     // job has not run
        As(Priya);
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;

        var detail = await Service.CorrectAsync(id, Fix(3, (9, 30), (18, 30)));
        Assert.Equal(AttendanceStatus.FullDay, detail.Status);
    }

    [Fact]
    public async Task Check_in_must_stay_on_the_records_own_date()
    {
        var id = await MissedDayAsync();
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.CorrectAsync(id,
            new CorrectAttendanceRequest(Ist(2, 9, 30), Ist(3, 18, 30), [], "Wrong date typed by mistake")));
        Assert.Contains("checkIn", ex.Errors.Keys);
    }

    [Fact]
    public async Task A_correction_on_a_weekend_record_stays_an_Extra_Day()
    {
        Clock.SetIst(2026, 11, 7, 10, 0);   // Saturday
        await Service.CheckInAsync();
        Clock.SetIst(2026, 11, 8, 9, 0);
        await Service.CloseStaleDaysAsync();
        As(Priya);
        var id = (await Db.AttendanceRecords.SingleAsync()).Id;

        var detail = await Service.CorrectAsync(id, Fix(7, (10, 0), (11, 0)));
        Assert.Equal(AttendanceStatus.ExtraDay, detail.Status);
    }

    [Fact]
    public async Task A_correction_on_a_half_day_leave_uses_the_halved_thresholds()
    {
        AddLeave(Rahul, D(3), D(3), half: true);
        var id = await MissedDayAsync();
        var detail = await Service.CorrectAsync(id, Fix(3, (9, 30), (13, 45)));   // 4h 15m
        Assert.Equal(AttendanceStatus.FullDay, detail.Status);
    }

    [Fact]
    public async Task An_unknown_record_is_not_found()
    {
        As(Priya);
        await Assert.ThrowsAsync<NotFoundException>(() => Service.CorrectAsync(999, Fix(3, (9, 0), (17, 0))));
        await Assert.ThrowsAsync<NotFoundException>(() => Service.GetDetailAsync(999));
    }

    // ---------- validator ----------

    private readonly CorrectAttendanceRequestValidator _validator = new(new FixedClock());

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Ist(5, 12, 0);   // 5 Nov, noon IST
    }

    [Fact]
    public void A_sensible_request_is_valid() => _validator.TestValidate(Fix(3, (9, 30), (18, 30))).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public void The_reason_is_mandatory_and_must_say_something(string reason) =>
        _validator.TestValidate(Fix(3, (9, 30), (18, 30), reason)).ShouldHaveValidationErrorFor(x => x.Reason);

    [Fact]
    public void The_reason_has_a_maximum_length()
    {
        _validator.TestValidate(Fix(3, (9, 30), (18, 30), new string('a', 501))).ShouldHaveValidationErrorFor(x => x.Reason);
        _validator.TestValidate(Fix(3, (9, 30), (18, 30), new string('a', 500))).ShouldNotHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void Check_out_must_come_after_check_in()
    {
        _validator.TestValidate(Fix(3, (18, 0), (9, 0))).ShouldHaveValidationErrorFor(x => x.CheckOut);
        _validator.TestValidate(Fix(3, (9, 0), (9, 0))).ShouldHaveValidationErrorFor(x => x.CheckOut);
    }

    [Fact]
    public void A_day_cannot_exceed_24_hours()
    {
        var tooLong = new CorrectAttendanceRequest(Ist(3, 9, 0), Ist(4, 9, 30), [], "Overnight shift, confirmed by manager");
        _validator.TestValidate(tooLong).ShouldHaveValidationErrorFor(x => x.CheckOut);
    }

    [Fact]
    public void Check_out_cannot_be_in_the_future() =>
        _validator.TestValidate(new CorrectAttendanceRequest(Ist(5, 9, 0), Ist(5, 18, 0), [], "Typed the wrong day by mistake"))
            .ShouldHaveValidationErrorFor(x => x.CheckOut);

    [Fact]
    public void Breaks_must_end_after_they_start()
    {
        var request = Fix(3, (9, 30), (18, 30), breaks: new CorrectedBreak(BreakType.Tea, Ist(3, 11, 0), Ist(3, 10, 0)));
        Assert.False(_validator.TestValidate(request).IsValid);
    }

    [Fact]
    public void Breaks_must_sit_inside_the_working_day()
    {
        var before = Fix(3, (9, 30), (18, 30), breaks: new CorrectedBreak(BreakType.Tea, Ist(3, 9, 0), Ist(3, 9, 15)));
        _validator.TestValidate(before).ShouldHaveValidationErrorFor("Breaks");
        var after = Fix(3, (9, 30), (18, 30), breaks: new CorrectedBreak(BreakType.Tea, Ist(3, 18, 20), Ist(3, 18, 40)));
        _validator.TestValidate(after).ShouldHaveValidationErrorFor("Breaks");
    }

    [Fact]
    public void Breaks_cannot_overlap()
    {
        var request = Fix(3, (9, 30), (18, 30), breaks: [
            new CorrectedBreak(BreakType.Lunch, Ist(3, 13, 0), Ist(3, 13, 45)),
            new CorrectedBreak(BreakType.Tea, Ist(3, 13, 30), Ist(3, 13, 50))]);
        _validator.TestValidate(request).ShouldHaveValidationErrorFor("Breaks");
    }

    [Fact]
    public void Back_to_back_breaks_are_fine()
    {
        var request = Fix(3, (9, 30), (18, 30), breaks: [
            new CorrectedBreak(BreakType.Lunch, Ist(3, 13, 0), Ist(3, 13, 45)),
            new CorrectedBreak(BreakType.Tea, Ist(3, 13, 45), Ist(3, 14, 0))]);
        _validator.TestValidate(request).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void There_is_a_cap_on_the_number_of_breaks()
    {
        var many = Enumerable.Range(0, 21).Select(i => new CorrectedBreak(BreakType.Personal, Ist(3, 10, 0).AddMinutes(i * 10), Ist(3, 10, 0).AddMinutes(i * 10 + 5))).ToArray();
        _validator.TestValidate(Fix(3, (9, 30), (18, 30), breaks: many)).ShouldHaveValidationErrorFor(x => x.Breaks);
    }

    [Fact]
    public void The_report_range_is_validated()
    {
        var v = new AttendanceReportQueryValidator();
        v.TestValidate(new AttendanceReportQuery(D(5), D(3))).ShouldHaveValidationErrorFor(x => x.To);
        v.TestValidate(new AttendanceReportQuery(D(1), D(30))).ShouldNotHaveValidationErrorFor(x => x.To);
        v.TestValidate(new AttendanceReportQuery(new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 1))).ShouldHaveValidationErrorFor(x => x.To);
        v.TestValidate(new AttendanceReportQuery(default, D(3))).ShouldHaveValidationErrorFor(x => x.From);
        v.TestValidate(new AttendanceReportQuery(D(1), D(3), PageSize: 500)).ShouldHaveValidationErrorFor(x => x.PageSize);
    }
}
