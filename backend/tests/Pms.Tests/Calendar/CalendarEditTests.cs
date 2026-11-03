using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Calendar;
using Pms.Application.Common;
using Pms.Domain.Enums;

namespace Pms.Tests.Calendar;

public class CalendarEditTests : CalendarTestBase
{
    public CalendarEditTests() => As(Priya);

    // ---------- create ----------

    [Fact]
    public async Task A_holiday_is_created_and_everyone_else_is_told_in_the_spec_words()
    {
        var created = await Service.CreateEventAsync(Holiday("Christmas", 25, month: 12));

        Assert.Equal("Christmas", created.Title);
        Assert.Equal(CalendarEventType.Holiday, created.Type);
        Assert.Equal("Priya Shah", created.CreatedBy);
        Assert.False(created.DatesLocked);

        var notes = await Db.Notifications.ToListAsync();
        Assert.All(notes, n => Assert.Equal("New holiday: Christmas, 25 Dec", n.Message));
        Assert.All(notes, n => Assert.Equal(NotificationType.CalendarItemAdded, n.Type));
        Assert.Equal(new[] { Rahul.Id, Sneha.Id, Admin.Id }.OrderBy(i => i), notes.Select(n => n.RecipientEmployeeId).OrderBy(i => i)); // not the person who added it
    }

    [Fact]
    public async Task Events_and_multi_day_holidays_read_naturally()
    {
        await Service.CreateEventAsync(Event("Quarterly Town Hall", 10));
        await Service.CreateEventAsync(Holiday("Diwali", 12, 14));

        var messages = (await Db.Notifications.Select(n => n.Message).ToListAsync()).Distinct().ToList();
        Assert.Contains("New event: Quarterly Town Hall, 10 Nov", messages);
        Assert.Contains("New holiday: Diwali, 12–14 Nov", messages);
    }

    [Fact]
    public async Task Inactive_employees_are_not_notified()
    {
        Sneha.IsActive = false;
        await Db.SaveChangesAsync();
        await Service.CreateEventAsync(Event("Town Hall", 10));
        Assert.DoesNotContain(await Db.Notifications.ToListAsync(), n => n.RecipientEmployeeId == Sneha.Id);
    }

    [Fact]
    public async Task The_title_is_tidied_and_a_blank_description_is_dropped()
    {
        var created = await Service.CreateEventAsync(new SaveCalendarEventRequest("  Town   Hall ", CalendarEventType.Event, D(10), D(10), "   "));
        Assert.Equal("Town Hall", created.Title);
        Assert.Null(created.Description);

        var withText = await Service.CreateEventAsync(new SaveCalendarEventRequest("Offsite", CalendarEventType.Event, D(11), D(11), "  Pune  "));
        Assert.Equal("Pune", withText.Description);
    }

    [Fact]
    public async Task The_same_item_cannot_be_added_twice()
    {
        await Service.CreateEventAsync(Holiday("Christmas", 25, month: 12));

        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.CreateEventAsync(Holiday("  CHRISTMAS ", 25, month: 12)));
        Assert.Contains("title", ex.Errors.Keys);
        Assert.Equal(1, await Db.CalendarEvents.CountAsync());
    }

    [Fact]
    public async Task Similar_items_that_differ_are_fine()
    {
        await Service.CreateEventAsync(Holiday("Christmas", 25, month: 12));
        await Service.CreateEventAsync(Holiday("Christmas", 26, month: 12));              // other date
        await Service.CreateEventAsync(Event("Christmas", 25, month: 12));                // other type
        Assert.Equal(3, await Db.CalendarEvents.CountAsync());
    }

    [Fact]
    public async Task A_holiday_that_was_forgotten_can_still_be_added_for_a_past_date()
    {
        var created = await Service.CreateEventAsync(Holiday("Dussehra", 20, month: 10));
        Assert.True(created.DatesLocked);   // already started, so its dates are locked from now on
    }

    // ---------- update ----------

    [Fact]
    public async Task An_upcoming_holiday_can_be_changed_in_full()
    {
        var created = await Service.CreateEventAsync(Holiday("Diwali", 12));
        var updated = await Service.UpdateEventAsync(created.Id, new SaveCalendarEventRequest("Diwali break", CalendarEventType.Holiday, D(12), D(14), "Three days"));

        Assert.Equal("Diwali break", updated.Title);
        Assert.Equal(D(14), updated.EndDate);
        Assert.Equal("Three days", updated.Description);
    }

    [Fact]
    public async Task An_event_can_be_edited_even_after_it_happened_but_a_started_holiday_only_by_title()
    {
        AddEvent(D(1, 10), null, "Old town hall", CalendarEventType.Event);
        var oldEvent = await Db.CalendarEvents.SingleAsync(e => e.Title == "Old town hall");
        var edited = await Service.UpdateEventAsync(oldEvent.Id, Event("Old town hall (recorded)", 2, month: 10));
        Assert.Equal(D(2, 10), edited.StartDate);

        AddHoliday(D(2, 10), title: "Past holiday");
        var holiday = await Db.CalendarEvents.SingleAsync(e => e.Title == "Past holiday");

        var renamed = await Service.UpdateEventAsync(holiday.Id, new SaveCalendarEventRequest("Past holiday renamed", CalendarEventType.Holiday, D(2, 10), D(2, 10), "Fixed the name"));
        Assert.Equal("Past holiday renamed", renamed.Title);

        var moved = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.UpdateEventAsync(holiday.Id, Holiday("Past holiday", 5, month: 10)));
        Assert.Equal("holiday_started", moved.Code);
        var retyped = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            Service.UpdateEventAsync(holiday.Id, new SaveCalendarEventRequest("Past holiday", CalendarEventType.Event, D(2, 10), D(2, 10), null)));
        Assert.Equal("holiday_started", retyped.Code);
    }

    [Fact]
    public async Task A_holiday_that_starts_today_is_already_locked()
    {
        AddHoliday(D(3), title: "Today's holiday");
        var holiday = await Db.CalendarEvents.SingleAsync();
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.UpdateEventAsync(holiday.Id, Holiday("Today's holiday", 4)));
    }

    [Fact]
    public async Task Saving_an_item_unchanged_does_not_count_as_a_duplicate_of_itself()
    {
        var created = await Service.CreateEventAsync(Holiday("Diwali", 12));
        Assert.NotNull(await Service.UpdateEventAsync(created.Id, Holiday("Diwali", 12)));
    }

    [Fact]
    public async Task Renaming_into_another_existing_item_is_a_duplicate()
    {
        await Service.CreateEventAsync(Holiday("Diwali", 12));
        var other = await Service.CreateEventAsync(Holiday("Dhanteras", 12));
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.UpdateEventAsync(other.Id, Holiday("Diwali", 12)));
    }

    [Fact]
    public async Task Unknown_items_are_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service.UpdateEventAsync(999, Holiday("Diwali", 12)));
        await Assert.ThrowsAsync<NotFoundException>(() => Service.DeleteEventAsync(999));
    }

    // ---------- delete ----------

    [Fact]
    public async Task An_upcoming_holiday_or_any_event_can_be_deleted()
    {
        var holiday = await Service.CreateEventAsync(Holiday("Diwali", 12));
        await Service.DeleteEventAsync(holiday.Id);
        AddEvent(D(1, 10), null, "Old event", CalendarEventType.Event);
        await Service.DeleteEventAsync((await Db.CalendarEvents.SingleAsync()).Id);
        Assert.Empty(await Db.CalendarEvents.ToListAsync());
    }

    [Fact]
    public async Task A_holiday_that_has_started_cannot_be_deleted()
    {
        AddHoliday(D(2, 10), title: "Past holiday");
        var id = (await Db.CalendarEvents.SingleAsync()).Id;
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => Service.DeleteEventAsync(id));
        Assert.Equal("holiday_started", ex.Code);
        Assert.Single(await Db.CalendarEvents.ToListAsync());
    }

    // ---------- leave day counts follow the holidays ----------

    private async Task<decimal> DaysAsync(LeaveRequestKey key) => (await Db.LeaveRequests.AsNoTracking().SingleAsync(l => l.Id == key.Id)).TotalDays;
    private readonly record struct LeaveRequestKey(int Id);

    [Fact]
    public async Task Adding_a_holiday_inside_pending_and_approved_leave_reduces_their_day_counts()
    {
        var pending = AddLeave(Rahul, D(10), D(11), status: LeaveStatus.Pending);
        var approved = AddLeave(Sneha, D(10), D(12));
        var elsewhere = AddLeave(Rahul, D(17), D(18));

        await Service.CreateEventAsync(Holiday("Local holiday", 11));

        Assert.Equal(1m, await DaysAsync(new(pending.Id)));
        Assert.Equal(2m, await DaysAsync(new(approved.Id)));
        Assert.Equal(2m, await DaysAsync(new(elsewhere.Id)));    // not touched
    }

    [Fact]
    public async Task Rejected_and_cancelled_leave_is_left_alone()
    {
        var rejected = AddLeave(Rahul, D(10), D(11), status: LeaveStatus.Rejected);
        var cancelled = AddLeave(Sneha, D(10), D(11), status: LeaveStatus.Cancelled);
        await Service.CreateEventAsync(Holiday("Local holiday", 11));
        Assert.Equal(2m, await DaysAsync(new(rejected.Id)));
        Assert.Equal(2m, await DaysAsync(new(cancelled.Id)));
    }

    [Fact]
    public async Task A_holiday_on_the_only_day_of_a_leave_brings_it_to_zero_days()
    {
        var single = AddLeave(Rahul, D(10), D(10));
        var half = AddLeave(Sneha, D(10), D(10), half: true);
        await Service.CreateEventAsync(Holiday("Local holiday", 10));
        Assert.Equal(0m, await DaysAsync(new(single.Id)));
        Assert.Equal(0m, await DaysAsync(new(half.Id)));
    }

    [Fact]
    public async Task Removing_a_holiday_gives_the_days_back()
    {
        var created = await Service.CreateEventAsync(Holiday("Local holiday", 11));
        var leave = AddLeave(Rahul, D(10), D(12), days: 2);      // counted while the holiday stood
        await Service.DeleteEventAsync(created.Id);
        Assert.Equal(3m, await DaysAsync(new(leave.Id)));
    }

    [Fact]
    public async Task Moving_a_holiday_recounts_both_the_old_and_new_dates()
    {
        var created = await Service.CreateEventAsync(Holiday("Local holiday", 11));
        var onOldDate = AddLeave(Rahul, D(10), D(11), days: 1);   // 11th was a holiday
        var onNewDate = AddLeave(Sneha, D(12), D(13));            // 2 days, about to lose one

        await Service.UpdateEventAsync(created.Id, Holiday("Local holiday", 13));

        Assert.Equal(2m, await DaysAsync(new(onOldDate.Id)));
        Assert.Equal(1m, await DaysAsync(new(onNewDate.Id)));
    }

    [Fact]
    public async Task Changing_only_the_title_does_not_recount_anything()
    {
        var created = await Service.CreateEventAsync(Holiday("Local holiday", 11));
        var leave = AddLeave(Rahul, D(10), D(12), days: 99);      // deliberately "wrong" so a recount would show
        await Service.UpdateEventAsync(created.Id, Holiday("Renamed holiday", 11));
        Assert.Equal(99m, await DaysAsync(new(leave.Id)));
    }

    [Fact]
    public async Task A_plain_event_never_changes_leave_counts()
    {
        var leave = AddLeave(Rahul, D(10), D(12));
        await Service.CreateEventAsync(Event("Town Hall", 11));
        Assert.Equal(3m, await DaysAsync(new(leave.Id)));
    }

    [Fact]
    public async Task Turning_an_event_into_a_holiday_and_back_recounts()
    {
        var created = await Service.CreateEventAsync(Event("Company day", 11));
        var leave = AddLeave(Rahul, D(10), D(12));

        await Service.UpdateEventAsync(created.Id, Holiday("Company day", 11));
        Assert.Equal(2m, await DaysAsync(new(leave.Id)));

        await Service.UpdateEventAsync(created.Id, Event("Company day", 11));
        Assert.Equal(3m, await DaysAsync(new(leave.Id)));
    }

    [Fact]
    public async Task Overlapping_holidays_count_a_day_only_once()
    {
        await Service.CreateEventAsync(Holiday("Festival", 11, 12));
        var leave = AddLeave(Rahul, D(10), D(13));
        await Service.CreateEventAsync(Holiday("Founders day", 12));
        Assert.Equal(2m, await DaysAsync(new(leave.Id)));   // 10th and 13th
    }

    // ---------- validators ----------

    private readonly SaveCalendarEventRequestValidator _validator = new();

    [Theory]
    [InlineData("ab", false)]
    [InlineData("abc", true)]
    [InlineData("  ab  ", false)]    // the spaces do not count
    [InlineData("", false)]
    public void The_title_needs_at_least_3_characters(string title, bool ok)
    {
        var result = _validator.TestValidate(Holiday(title, 10));
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Title);
        else result.ShouldHaveValidationErrorFor(x => x.Title);
    }

    [Fact]
    public void The_title_has_a_maximum_of_100()
    {
        _validator.TestValidate(Holiday(new string('a', 100), 10)).ShouldNotHaveValidationErrorFor(x => x.Title);
        _validator.TestValidate(Holiday(new string('a', 101), 10)).ShouldHaveValidationErrorFor(x => x.Title);
    }

    [Fact]
    public void The_end_cannot_be_before_the_start()
    {
        _validator.TestValidate(Holiday("Diwali", 14, 12)).ShouldHaveValidationErrorFor(x => x.EndDate);
        _validator.TestValidate(Holiday("Diwali", 12, 12)).ShouldNotHaveValidationErrorFor(x => x.EndDate);
    }

    [Fact]
    public void Dates_are_required_and_the_length_is_capped()
    {
        _validator.TestValidate(Holiday("Diwali", 12) with { StartDate = default }).ShouldHaveValidationErrorFor(x => x.StartDate);
        _validator.TestValidate(Holiday("Diwali", 12) with { EndDate = default }).ShouldHaveValidationErrorFor(x => x.EndDate);
        _validator.TestValidate(Holiday("Diwali", 12) with { StartDate = new DateOnly(1999, 1, 1), EndDate = new DateOnly(1999, 1, 2) }).ShouldHaveValidationErrorFor(x => x.StartDate);
        _validator.TestValidate(new SaveCalendarEventRequest("Shutdown", CalendarEventType.Event, D(1), D(31, 12), null)).ShouldHaveValidationErrorFor(x => x.EndDate);
    }

    [Fact]
    public void The_type_and_description_are_checked()
    {
        _validator.TestValidate(Holiday("Diwali", 12) with { Type = (CalendarEventType)9 }).ShouldHaveValidationErrorFor(x => x.Type);
        _validator.TestValidate(Holiday("Diwali", 12) with { Description = new string('d', 1001) }).ShouldHaveValidationErrorFor(x => x.Description);
        _validator.TestValidate(Holiday("Diwali", 12) with { Description = new string('d', 1000) }).ShouldNotHaveValidationErrorFor(x => x.Description);
    }
}
