using System.Text.Json;
using FluentValidation.TestHelper;
using Pms.Application.Calendar;
using Pms.Application.Common;
using Pms.Domain.Enums;

namespace Pms.Tests.Calendar;

public class CalendarQueryTests : CalendarTestBase
{
    // ---------- holidays and events ----------

    [Fact]
    public async Task Holidays_and_events_in_the_range_are_listed_with_the_right_kind()
    {
        AddHoliday(D(14), title: "Guru Nanak Jayanti");
        AddEvent(D(10), null, "Quarterly Town Hall", CalendarEventType.Event);
        AddHoliday(D(25, 12), title: "Christmas");   // outside November

        var items = await Service.GetAsync(November);

        Assert.Equal(new[] { "Quarterly Town Hall", "Guru Nanak Jayanti" }, items.Where(i => i.Kind is CalendarItemKind.Holiday or CalendarItemKind.Event).Select(i => i.Title).ToArray());
        Assert.Equal(CalendarItemKind.Event, items.Single(i => i.Title == "Quarterly Town Hall").Kind);
        Assert.Equal(CalendarItemKind.Holiday, items.Single(i => i.Title == "Guru Nanak Jayanti").Kind);
    }

    [Fact]
    public async Task A_multi_day_item_that_overlaps_either_edge_of_the_range_is_included()
    {
        AddHoliday(D(28, 10), D(2), "Autumn break");          // 28 Oct - 2 Nov, runs into the range
        AddHoliday(D(29), D(3, 12), "Winter break");           // 29 Nov - 3 Dec, runs out of it
        AddHoliday(D(20, 10), D(25, 10), "Entirely before");
        AddHoliday(D(5, 12), D(6, 12), "Entirely after");

        var titles = (await Service.GetAsync(November)).Select(i => i.Title).ToList();

        Assert.Contains("Autumn break", titles);
        Assert.Contains("Winter break", titles);
        Assert.DoesNotContain("Entirely before", titles);
        Assert.DoesNotContain("Entirely after", titles);
    }

    // ---------- who sees whose leave ----------

    private void SeedLeaves()
    {
        AddLeave(Rahul, D(10), D(11));                                            // approved
        AddLeave(Sneha, D(17), D(17), half: true);                                 // approved, half day
        AddLeave(Sneha, D(12), D(12), status: LeaveStatus.Pending);
        AddLeave(Rahul, D(18), D(18), status: LeaveStatus.Rejected);
        AddLeave(Rahul, D(19), D(19), status: LeaveStatus.Cancelled);
    }

    [Fact]
    public async Task An_Employee_sees_only_their_own_approved_leave()
    {
        SeedLeaves();
        As(Rahul);

        var leaves = (await Service.GetAsync(November)).Where(i => i.Kind == CalendarItemKind.Leave).ToList();

        var mine = Assert.Single(leaves);
        Assert.Equal(Rahul.Id, mine.EmployeeId);
        Assert.True(mine.IsMine);
        Assert.Equal("Rahul Patil", mine.Title);
        Assert.Equal("Casual Leave", mine.Subtitle);
        Assert.Equal((D(10), D(11)), (mine.Start, mine.End));
    }

    [Fact]
    public async Task Another_Employee_cannot_see_it_either_and_gets_only_their_own()
    {
        SeedLeaves();
        As(Sneha);

        var leaves = (await Service.GetAsync(November)).Where(i => i.Kind == CalendarItemKind.Leave).ToList();

        var mine = Assert.Single(leaves);
        Assert.Equal(Sneha.Id, mine.EmployeeId);
        Assert.Equal("Casual Leave · half day", mine.Subtitle);
    }

    [Theory]
    [InlineData("HR")]
    [InlineData("Admin")]
    public async Task HR_and_Admin_see_everyones_approved_leave_and_nothing_that_is_not_approved(string role)
    {
        SeedLeaves();
        As(role == "HR" ? Priya : Admin);

        var leaves = (await Service.GetAsync(November)).Where(i => i.Kind == CalendarItemKind.Leave).ToList();

        Assert.Equal(new[] { Rahul.Id, Sneha.Id }, leaves.Select(l => l.EmployeeId!.Value).ToArray());   // Pending, Rejected and Cancelled are never shown
        Assert.All(leaves, l => Assert.False(l.IsMine));
    }

    [Fact]
    public async Task An_Employee_with_no_leave_sees_none_even_when_others_have_some()
    {
        AddLeave(Rahul, D(10), D(11));
        As(Sneha);
        Assert.DoesNotContain(await Service.GetAsync(November), i => i.Kind == CalendarItemKind.Leave);
    }

    // ---------- birthdays and anniversaries ----------

    [Fact]
    public async Task Everyone_sees_everyones_birthday_and_it_carries_no_birth_year()
    {
        WithBirthday(Sneha, new DateOnly(1996, 11, 8));
        As(Rahul);   // an ordinary employee

        var birthday = (await Service.GetAsync(November)).Single(i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Sneha.Id);

        Assert.Equal(D(8), birthday.Start);
        Assert.Equal(D(8), birthday.End);
        Assert.Equal("Sneha Kulkarni", birthday.Title);
        Assert.DoesNotContain("1996", JsonSerializer.Serialize(birthday));   // the year of birth is never exposed
    }

    [Fact]
    public async Task A_birthday_lands_in_whichever_year_was_asked_for()
    {
        WithBirthday(Sneha, new DateOnly(1996, 11, 8));
        var in2027 = await Service.GetAsync(new CalendarQuery(new DateOnly(2027, 11, 1), new DateOnly(2027, 11, 30)));
        Assert.Equal(new DateOnly(2027, 11, 8), in2027.Single(i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Sneha.Id).Start);
    }

    [Fact]
    public async Task Inactive_employees_have_no_birthday_or_anniversary()
    {
        WithBirthday(Sneha, new DateOnly(1996, 11, 8));
        Sneha.IsActive = false;
        await Db.SaveChangesAsync();
        Assert.DoesNotContain(await Service.GetAsync(November), i => i.EmployeeId == Sneha.Id);
    }

    [Fact]
    public async Task A_birthday_before_the_joining_date_is_not_shown()
    {
        WithBirthday(Sneha, new DateOnly(1996, 3, 5), joined: new DateOnly(2023, 6, 12));
        var march2023 = await Service.GetAsync(new CalendarQuery(new DateOnly(2023, 3, 1), new DateOnly(2023, 3, 31)));
        Assert.DoesNotContain(march2023, i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Sneha.Id);

        var march2024 = await Service.GetAsync(new CalendarQuery(new DateOnly(2024, 3, 1), new DateOnly(2024, 3, 31)));
        Assert.Contains(march2024, i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Sneha.Id);
    }

    [Fact]
    public async Task A_29_February_birthday_falls_on_the_28th_in_other_years()
    {
        WithBirthday(Sneha, new DateOnly(1996, 2, 29));

        var normal = await Service.GetAsync(new CalendarQuery(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)));
        Assert.Equal(new DateOnly(2027, 2, 28), normal.Single(i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Sneha.Id).Start);

        var leap = await Service.GetAsync(new CalendarQuery(new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)));
        Assert.Equal(new DateOnly(2028, 2, 29), leap.Single(i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Sneha.Id).Start);
    }

    [Fact]
    public async Task A_range_over_New_Year_finds_birthdays_on_both_sides()
    {
        WithBirthday(Sneha, new DateOnly(1996, 12, 25));
        WithBirthday(Rahul, new DateOnly(1997, 1, 3));

        var items = (await Service.GetAsync(new CalendarQuery(new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 10))))
            .Where(i => i.Kind == CalendarItemKind.Birthday).ToList();

        Assert.Equal(new[] { new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 3) }, items.Where(i => i.EmployeeId is not null && (i.EmployeeId == Sneha.Id || i.EmployeeId == Rahul.Id)).Select(i => i.Start).ToArray());
    }

    [Fact]
    public async Task Work_anniversaries_show_the_number_of_years()
    {
        WithBirthday(Rahul, new DateOnly(1997, 2, 4), joined: new DateOnly(2023, 11, 12));   // 3 years in Nov 2026
        WithBirthday(Sneha, new DateOnly(1996, 2, 4), joined: new DateOnly(2025, 11, 20));   // 1 year
        var newcomer = AddPerson("EMP0050", "Aisha", "Khan", Pms.Domain.Common.Roles.Employee, joined: new DateOnly(2026, 11, 2));

        var anniversaries = (await Service.GetAsync(November)).Where(i => i.Kind == CalendarItemKind.Anniversary).ToList();

        Assert.Equal("3 years", anniversaries.Single(i => i.EmployeeId == Rahul.Id).Subtitle);
        Assert.Equal("1 year", anniversaries.Single(i => i.EmployeeId == Sneha.Id).Subtitle);
        Assert.DoesNotContain(anniversaries, i => i.EmployeeId == newcomer.Id);                 // the joining day itself is not an anniversary
        Assert.Equal(new DateOnly(2026, 11, 12), anniversaries.Single(i => i.EmployeeId == Rahul.Id).Start);
    }

    [Fact]
    public async Task Everyone_including_Admin_sees_them_and_the_viewer_is_marked()
    {
        WithBirthday(Rahul, new DateOnly(1997, 11, 4));
        foreach (var viewer in new[] { Rahul, Sneha, Priya, Admin })
        {
            As(viewer);
            var birthday = (await Service.GetAsync(November)).Single(i => i.Kind == CalendarItemKind.Birthday && i.EmployeeId == Rahul.Id);
            Assert.Equal(viewer.Id == Rahul.Id, birthday.IsMine);
        }
    }

    // ---------- ordering and validation ----------

    [Fact]
    public async Task Items_come_back_in_date_order_then_kind()
    {
        WithBirthday(Sneha, new DateOnly(1996, 11, 10));
        AddEvent(D(10), null, "Town Hall", CalendarEventType.Event);
        AddHoliday(D(10), title: "Local holiday");
        AddHoliday(D(5), title: "Earlier holiday");

        var items = (await Service.GetAsync(November)).Where(i => i.Start is var s && (s == D(5) || s == D(10)) && i.Kind != CalendarItemKind.Anniversary).ToList();

        Assert.Equal(new[] { "Earlier holiday", "Local holiday", "Town Hall", "Sneha Kulkarni" }, items.Select(i => i.Title).ToArray());
    }

    [Fact]
    public void The_range_is_validated()
    {
        var v = new CalendarQueryValidator();
        v.TestValidate(new CalendarQuery(D(1), D(30))).ShouldNotHaveAnyValidationErrors();
        v.TestValidate(new CalendarQuery(D(30), D(1))).ShouldHaveValidationErrorFor(x => x.To);
        v.TestValidate(new CalendarQuery(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).ShouldHaveValidationErrorFor(x => x.To);
        v.TestValidate(new CalendarQuery(default, D(30))).ShouldHaveValidationErrorFor(x => x.From);
        v.TestValidate(new CalendarQuery(D(1), default)).ShouldHaveValidationErrorFor(x => x.To);
    }

    // ---------- upcoming ----------

    [Fact]
    public async Task Upcoming_lists_the_next_holidays_and_events_starting_with_one_under_way()
    {
        AddHoliday(D(1, 10), title: "Long past");
        AddHoliday(D(2), D(4), "Under way");           // 2-4 Nov, today is the 3rd
        AddEvent(D(10), null, "Town Hall", CalendarEventType.Event);
        AddHoliday(D(14), title: "Guru Nanak Jayanti");
        AddHoliday(D(25, 12), title: "Christmas");
        WithBirthday(Sneha, new DateOnly(1996, 11, 8));
        AddLeave(Rahul, D(10), D(11));

        var upcoming = await Service.GetUpcomingAsync(3);

        Assert.Equal(new[] { "Under way", "Town Hall", "Guru Nanak Jayanti" }, upcoming.Select(i => i.Title).ToArray());
        Assert.All(upcoming, i => Assert.True(i.Kind is CalendarItemKind.Holiday or CalendarItemKind.Event));   // never leave or birthdays
    }

    [Fact]
    public async Task Upcoming_is_empty_when_there_is_nothing_ahead()
    {
        AddHoliday(D(1, 10), title: "Long past");
        Assert.Empty(await Service.GetUpcomingAsync(5));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    [InlineData(-1)]
    public async Task Upcoming_limits_how_many_can_be_asked_for(int take)
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.GetUpcomingAsync(take));
        Assert.Contains("take", ex.Errors.Keys);
    }
}
