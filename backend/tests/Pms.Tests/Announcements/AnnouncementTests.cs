using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Announcements;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Infrastructure.Announcements;
using Pms.Infrastructure.Persistence;
using Pms.Tests.Support;

namespace Pms.Tests.Announcements;

/// <summary>The shared test world plus an AnnouncementService wired to it. Today is Tuesday 3 Nov 2026.</summary>
public class AnnouncementTests : TestWorld
{
    private readonly AnnouncementService Service;

    public AnnouncementTests()
    {
        Service = new AnnouncementService(Db, Caller, new NotificationPublisher(Db), Clock, NullLogger<AnnouncementService>.Instance);
        As(Priya);
    }

    private static SaveAnnouncementRequest Post(string title = "Office closed Friday", string body = "The office is closed this Friday for maintenance.",
        bool pinned = false, DateOnly? expires = null) => new(title, body, pinned, expires);

    private async Task<Announcement> AddRawAsync(string title, DateOnly? expires = null, bool pinned = false)
    {
        var a = new Announcement { Title = title, Body = "Body text", IsPinned = pinned, ExpiresOn = expires, CreatedByEmployeeId = Priya.Id };
        Db.Announcements.Add(a);
        await Db.SaveChangesAsync();
        return a;
    }

    // ---------- create ----------

    [Fact]
    public async Task Posting_tells_everyone_else_with_the_title_and_a_link_to_the_page()
    {
        var created = await Service.CreateAsync(Post("Office closed Friday"));

        Assert.Equal("Office closed Friday", created.Title);
        Assert.Equal("Priya Shah", created.CreatedBy);
        Assert.False(created.IsExpired);

        var notes = await Db.Notifications.ToListAsync();
        Assert.All(notes, n =>
        {
            Assert.Equal(NotificationType.Announcement, n.Type);
            Assert.Equal("New announcement", n.Title);
            Assert.Equal("New announcement: Office closed Friday", n.Message);
            Assert.Equal("/announcements", n.Link);
        });
        Assert.Equal(new[] { Rahul.Id, Sneha.Id, Admin.Id }.OrderBy(i => i), notes.Select(n => n.RecipientEmployeeId).OrderBy(i => i));   // not the author
    }

    [Fact]
    public async Task Inactive_employees_are_not_notified()
    {
        Sneha.IsActive = false;
        await Db.SaveChangesAsync();

        await Service.CreateAsync(Post());

        Assert.DoesNotContain(await Db.Notifications.ToListAsync(), n => n.RecipientEmployeeId == Sneha.Id);
    }

    [Fact]
    public async Task The_title_is_tidied_and_the_body_is_trimmed_but_keeps_its_line_breaks()
    {
        var created = await Service.CreateAsync(Post("  Office   closed  ", "  Line one\n\nLine   two  "));

        Assert.Equal("Office closed", created.Title);
        Assert.Equal("Line one\n\nLine   two", created.Body);
    }

    [Fact]
    public async Task A_long_title_never_stops_the_notification_from_saving()
    {
        var longTitle = new string('A', 100);

        await Service.CreateAsync(Post(longTitle));

        Assert.All(await Db.Notifications.ToListAsync(), n => Assert.Equal("New announcement: " + longTitle, n.Message));
    }

    // ---------- reading ----------

    [Fact]
    public async Task Pinned_come_first_then_newest_first()
    {
        await AddRawAsync("Old");
        await AddRawAsync("Pinned old", pinned: true);
        await AddRawAsync("Newest");
        await AddRawAsync("Pinned newest", pinned: true);

        var titles = (await Service.GetAsync(new AnnouncementQuery())).Select(a => a.Title).ToArray();

        Assert.Equal(new[] { "Pinned newest", "Pinned old", "Newest", "Old" }, titles);
    }

    [Fact]
    public async Task An_announcement_is_shown_through_its_last_day_and_hidden_the_day_after()
    {
        await AddRawAsync("Until today", expires: D(3));
        await AddRawAsync("Until yesterday", expires: D(2));
        await AddRawAsync("No end date");

        As(Rahul);
        Assert.Equal(new[] { "No end date", "Until today" }, (await Service.GetAsync(new AnnouncementQuery())).Select(a => a.Title).OrderBy(t => t));

        Clock.SetIst(2026, 11, 4, 9, 0);
        Assert.Equal(new[] { "No end date" }, (await Service.GetAsync(new AnnouncementQuery())).Select(a => a.Title));
    }

    [Fact]
    public async Task An_employee_cannot_ask_for_expired_ones_but_HR_and_Admin_can()
    {
        await AddRawAsync("Current");
        await AddRawAsync("Expired", expires: D(1));

        As(Rahul);
        Assert.Single(await Service.GetAsync(new AnnouncementQuery(IncludeExpired: true)));

        foreach (var manager in new[] { Priya, Admin })
        {
            As(manager);
            var all = await Service.GetAsync(new AnnouncementQuery(IncludeExpired: true));
            Assert.Equal(2, all.Count);
            Assert.True(all.Single(a => a.Title == "Expired").IsExpired);
            Assert.False(all.Single(a => a.Title == "Current").IsExpired);
            Assert.Single(await Service.GetAsync(new AnnouncementQuery()));   // and without the flag, just the current one
        }
    }

    [Fact]
    public async Task Take_limits_how_many_come_back()
    {
        for (var i = 1; i <= 5; i++) await AddRawAsync($"Notice {i}");

        Assert.Equal(3, (await Service.GetAsync(new AnnouncementQuery(Take: 3))).Count);
    }

    [Fact]
    public async Task Nothing_posted_gives_an_empty_list()
    {
        Assert.Empty(await Service.GetAsync(new AnnouncementQuery()));
    }

    // ---------- update and delete ----------

    [Fact]
    public async Task Editing_changes_the_announcement_without_telling_people_again()
    {
        var created = await Service.CreateAsync(Post("First title"));
        var notifications = await Db.Notifications.CountAsync();

        var updated = await Service.UpdateAsync(created.Id, Post("Second title", "New text", pinned: true, expires: D(20)));

        Assert.Equal("Second title", updated.Title);
        Assert.Equal("New text", updated.Body);
        Assert.True(updated.IsPinned);
        Assert.Equal(D(20), updated.ExpiresOn);
        Assert.Equal(notifications, await Db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Editing_can_remove_the_end_date_and_the_pin()
    {
        var created = await Service.CreateAsync(Post(pinned: true, expires: D(20)));

        var updated = await Service.UpdateAsync(created.Id, Post(pinned: false, expires: null));

        Assert.False(updated.IsPinned);
        Assert.Null(updated.ExpiresOn);
    }

    [Fact]
    public async Task An_expired_announcement_can_be_extended()
    {
        var expired = await AddRawAsync("Old news", expires: D(1));

        var updated = await Service.UpdateAsync(expired.Id, Post("Old news", expires: D(30)));

        Assert.False(updated.IsExpired);
    }

    [Fact]
    public async Task Any_HR_or_Admin_can_edit_and_delete_what_someone_else_posted()
    {
        var created = await Service.CreateAsync(Post());   // by Priya
        As(Admin);

        await Service.UpdateAsync(created.Id, Post("Edited by Admin"));
        await Service.DeleteAsync(created.Id);

        Assert.Empty(await Db.Announcements.ToListAsync());
    }

    [Fact]
    public async Task Unknown_ids_are_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service.UpdateAsync(999, Post()));
        await Assert.ThrowsAsync<NotFoundException>(() => Service.DeleteAsync(999));
    }

    [Fact]
    public async Task Deleting_removes_it_from_the_list()
    {
        var created = await Service.CreateAsync(Post());

        await Service.DeleteAsync(created.Id);

        Assert.Empty(await Service.GetAsync(new AnnouncementQuery(IncludeExpired: true)));
    }

    // ---------- validation ----------

    private SaveAnnouncementRequestValidator Validator => new();

    [Theory]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("Hi", false)]
    [InlineData("Hey", true)]
    public void The_title_needs_at_least_three_characters(string title, bool ok)
    {
        var result = Validator.TestValidate(Post(title));
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Title); else result.ShouldHaveValidationErrorFor(x => x.Title);
    }

    [Fact]
    public void The_title_can_be_at_most_100_characters()
    {
        Validator.TestValidate(Post(new string('A', 100))).ShouldNotHaveValidationErrorFor(x => x.Title);
        Validator.TestValidate(Post(new string('A', 101))).ShouldHaveValidationErrorFor(x => x.Title).WithErrorMessage("Title can be at most 100 characters.");
    }

    [Fact]
    public void The_text_is_required_and_limited_to_2000_characters()
    {
        Validator.TestValidate(Post(body: "")).ShouldHaveValidationErrorFor(x => x.Body);
        Validator.TestValidate(Post(body: "   ")).ShouldHaveValidationErrorFor(x => x.Body);
        Validator.TestValidate(Post(body: new string('B', 2000))).ShouldNotHaveValidationErrorFor(x => x.Body);
        Validator.TestValidate(Post(body: new string('B', 2001))).ShouldHaveValidationErrorFor(x => x.Body);
    }

    [Fact]
    public void The_last_day_may_be_empty_but_not_after_2100()
    {
        Validator.TestValidate(Post(expires: null)).ShouldNotHaveValidationErrorFor(x => x.ExpiresOn);
        Validator.TestValidate(Post(expires: D(3))).ShouldNotHaveValidationErrorFor(x => x.ExpiresOn);
        Validator.TestValidate(Post(expires: new DateOnly(2101, 1, 1))).ShouldHaveValidationErrorFor(x => x.ExpiresOn);
    }

    // ---------- the last day and the past (judged by the service, which knows the stored date) ----------

    [Fact]
    public async Task A_new_announcement_cannot_end_in_the_past_but_may_end_today()
    {
        await Service.CreateAsync(Post(expires: D(3)));
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => Service.CreateAsync(Post(expires: D(2))));
        Assert.Equal("The last day shown cannot be in the past.", ex.Errors["expiresOn"].Single());
    }

    [Fact]
    public async Task An_expired_announcement_can_be_edited_while_keeping_its_old_end_date()
    {
        var expired = await AddRawAsync("Old news", expires: D(1));

        var updated = await Service.UpdateAsync(expired.Id, Post("Corrected title", "Corrected text", expires: D(1)));

        Assert.Equal("Corrected title", updated.Title);
        Assert.Equal(D(1), updated.ExpiresOn);
        Assert.True(updated.IsExpired);
    }

    [Fact]
    public async Task An_expired_announcement_cannot_be_moved_to_a_different_past_date()
    {
        var expired = await AddRawAsync("Old news", expires: D(1));
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.UpdateAsync(expired.Id, Post("Old news", expires: D(2))));
    }

    [Fact]
    public async Task Today_is_judged_in_IST_not_UTC()
    {
        Clock.SetIst(2026, 11, 4, 1, 0);   // still 3 Nov in UTC

        await Service.CreateAsync(Post(expires: D(4)));
        await Assert.ThrowsAsync<ValidationAppException>(() => Service.CreateAsync(Post(expires: D(3))));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Take_is_between_1_and_100(int take, bool ok)
    {
        var result = new AnnouncementQueryValidator().TestValidate(new AnnouncementQuery(take));
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Take); else result.ShouldHaveValidationErrorFor(x => x.Take);
    }
}
