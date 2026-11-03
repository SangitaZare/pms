using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Notifications;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Infrastructure.Notifications;
using Pms.Tests.Support;

namespace Pms.Tests.Notifications;

public class NotificationServiceTests : TestWorld
{
    private readonly NotificationService _service;

    public NotificationServiceTests() => _service = new NotificationService(Db, Caller);

    /// <summary>Adds one notification. CreatedAtUtc is stamped on insert, so tests add items oldest first.</summary>
    private async Task<Notification> AddAsync(Employee to, string message, bool read = false, NotificationType type = NotificationType.LeaveApproved)
    {
        var n = new Notification { RecipientEmployeeId = to.Id, Type = type, Title = "Title", Message = message, Link = "/leaves", IsRead = read };
        Db.Notifications.Add(n);
        await Db.SaveChangesAsync();
        return n;
    }

    // ---------- listing ----------

    [Fact]
    public async Task Only_my_own_notifications_are_listed_newest_first()
    {
        await AddAsync(Rahul, "oldest");
        await AddAsync(Rahul, "middle");
        await AddAsync(Rahul, "newest");
        await AddAsync(Sneha, "someone else's");
        await AddAsync(Priya, "HR only");
        As(Rahul);

        var page = await _service.ListAsync(new NotificationListQuery());

        Assert.Equal(new[] { "newest", "middle", "oldest" }, page.Items.Select(i => i.Message).ToArray());
        Assert.Equal(3, page.Total);
    }

    [Fact]
    public async Task Each_item_carries_what_the_bell_needs_to_open_it()
    {
        await AddAsync(Rahul, "Your Casual Leave for 10–11 Nov was approved");
        As(Rahul);

        var item = (await _service.ListAsync(new NotificationListQuery())).Items.Single();

        Assert.Equal(NotificationType.LeaveApproved, item.Type);
        Assert.Equal("/leaves", item.Link);
        Assert.False(item.IsRead);
        Assert.Equal("Your Casual Leave for 10–11 Nov was approved", item.Message);
    }

    [Fact]
    public async Task Unread_only_filters_the_list_and_the_total()
    {
        await AddAsync(Rahul, "read one", read: true);
        await AddAsync(Rahul, "unread one");
        As(Rahul);

        var unread = await _service.ListAsync(new NotificationListQuery(UnreadOnly: true));
        Assert.Equal("unread one", Assert.Single(unread.Items).Message);
        Assert.Equal(1, unread.Total);
        Assert.Equal(2, (await _service.ListAsync(new NotificationListQuery())).Total);
    }

    [Fact]
    public async Task History_pages_without_repeating_or_skipping_items()
    {
        for (var i = 1; i <= 7; i++)
            await AddAsync(Rahul, $"n{i}");   // n7 is the newest
        As(Rahul);

        var first = await _service.ListAsync(new NotificationListQuery(PageSize: 3));
        var second = await _service.ListAsync(new NotificationListQuery(Page: 2, PageSize: 3));
        var third = await _service.ListAsync(new NotificationListQuery(Page: 3, PageSize: 3));
        var beyond = await _service.ListAsync(new NotificationListQuery(Page: 4, PageSize: 3));

        Assert.Equal(new[] { "n7", "n6", "n5" }, first.Items.Select(i => i.Message).ToArray());
        Assert.Equal(new[] { "n4", "n3", "n2" }, second.Items.Select(i => i.Message).ToArray());
        Assert.Equal(new[] { "n1" }, third.Items.Select(i => i.Message).ToArray());
        Assert.Empty(beyond.Items);
        Assert.All(new[] { first, second, third, beyond }, p => Assert.Equal(7, p.Total));
    }

        [Fact]
    public async Task A_person_with_no_notifications_gets_an_empty_page()
    {
        As(Sneha);
        var page = await _service.ListAsync(new NotificationListQuery());
        Assert.Empty(page.Items);
        Assert.Equal(0, page.Total);
    }

    // ---------- the bell count ----------

    [Fact]
    public async Task The_count_is_my_unread_ones_only()
    {
        await AddAsync(Rahul, "u1");
        await AddAsync(Rahul, "u2");
        await AddAsync(Rahul, "read", read: true);
        await AddAsync(Sneha, "not mine");
        await AddAsync(Sneha, "not mine either");

        As(Rahul);
        Assert.Equal(2, (await _service.GetUnreadCountAsync()).Count);
        As(Sneha);
        Assert.Equal(2, (await _service.GetUnreadCountAsync()).Count);
        As(Priya);
        Assert.Equal(0, (await _service.GetUnreadCountAsync()).Count);
    }

    // ---------- mark one ----------

    [Fact]
    public async Task Marking_one_read_lowers_the_count_and_leaves_the_rest()
    {
        var first = await AddAsync(Rahul, "u1");
        await AddAsync(Rahul, "u2");
        As(Rahul);

        var marked = await _service.MarkReadAsync(first.Id);

        Assert.True(marked.IsRead);
        Assert.Equal(1, (await _service.GetUnreadCountAsync()).Count);
        Assert.Equal(new[] { true, false }, (await _service.ListAsync(new NotificationListQuery())).Items.OrderBy(i => i.Id).Select(i => i.IsRead).ToArray());
    }

    [Fact]
    public async Task Marking_read_twice_is_harmless()
    {
        var n = await AddAsync(Rahul, "u1");
        As(Rahul);
        await _service.MarkReadAsync(n.Id);
        Assert.True((await _service.MarkReadAsync(n.Id)).IsRead);
        Assert.Equal(0, (await _service.GetUnreadCountAsync()).Count);
    }

    [Fact]
    public async Task Someone_elses_notification_cannot_be_marked_and_looks_like_it_does_not_exist()
    {
        var theirs = await AddAsync(Sneha, "private to Sneha");
        As(Rahul);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.MarkReadAsync(theirs.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.MarkReadAsync(99999));   // same answer as a real one that is not yours
        Assert.False((await Db.Notifications.AsNoTracking().SingleAsync(x => x.Id == theirs.Id)).IsRead);
    }

    // ---------- mark all ----------

    [Fact]
    public async Task Mark_all_clears_my_unread_and_reports_how_many()
    {
        await AddAsync(Rahul, "u1");
        await AddAsync(Rahul, "u2");
        await AddAsync(Rahul, "u3");
        await AddAsync(Rahul, "already", read: true);
        As(Rahul);

        var result = await _service.MarkAllReadAsync();

        Assert.Equal(3, result.Marked);
        Assert.Equal(0, (await _service.GetUnreadCountAsync()).Count);
        Assert.Equal(4, (await _service.ListAsync(new NotificationListQuery())).Total);   // history is kept
    }

    [Fact]
    public async Task Mark_all_never_touches_other_peoples_notifications()
    {
        await AddAsync(Rahul, "mine");
        var theirs = await AddAsync(Sneha, "hers");
        var hr = await AddAsync(Priya, "HR's");
        As(Rahul);

        await _service.MarkAllReadAsync();

        Assert.False((await Db.Notifications.AsNoTracking().SingleAsync(x => x.Id == theirs.Id)).IsRead);
        Assert.False((await Db.Notifications.AsNoTracking().SingleAsync(x => x.Id == hr.Id)).IsRead);
    }

    [Fact]
    public async Task Mark_all_with_nothing_unread_is_a_no_op()
    {
        As(Rahul);
        Assert.Equal(0, (await _service.MarkAllReadAsync()).Marked);
    }

    [Fact]
    public async Task Admin_has_a_bell_like_everyone_else()
    {
        await AddAsync(Admin, "Priya Shah applied for 1 day Casual Leave (10 Nov)");
        As(Admin);
        Assert.Equal(1, (await _service.GetUnreadCountAsync()).Count);
    }

    // ---------- the real producers feed the real bell ----------

    [Fact]
    public async Task Notifications_queued_by_the_publisher_show_up_once_saved()
    {
        var publisher = new Pms.Infrastructure.Persistence.NotificationPublisher(Db);
        publisher.Add(Rahul.Id, NotificationType.LeaveApproved, "Leave approved", "Your Casual Leave for 10–11 Nov was approved", "/leaves");
        await Db.SaveChangesAsync();

        As(Rahul);
        var item = (await _service.ListAsync(new NotificationListQuery())).Items.Single();
        Assert.Equal("Leave approved", item.Title);
        Assert.False(item.IsRead);
        Assert.Equal(DateTimeKind.Utc, item.CreatedAtUtc.Kind);
    }

    // ---------- query validation ----------

    [Theory]
    [InlineData(1, 20, true)]
    [InlineData(0, 20, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 100, true)]
    [InlineData(1, 101, false)]
    public void Paging_is_bounded(int page, int pageSize, bool ok)
    {
        var result = new NotificationListQueryValidator().TestValidate(new NotificationListQuery(Page: page, PageSize: pageSize));
        if (ok) result.ShouldNotHaveAnyValidationErrors();
        else Assert.False(result.IsValid);
    }
}
