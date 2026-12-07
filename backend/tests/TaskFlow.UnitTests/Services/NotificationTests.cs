using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Paging;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class NotificationTests : IDisposable
{
    private readonly TestFixture _fx = new();
    private User _owner = null!;
    private User _dev = null!;
    private Project _project = null!;
    private static readonly DateOnly Today = TestFixture.Today;

    private async Task ArrangeAsync()
    {
        _owner = await _fx.AddUserAsync("Owner");
        _dev = await _fx.AddUserAsync("Dev");
        _project = await _fx.AddProjectAsync("Board", _owner, _dev);
    }

    [Fact]
    public async Task Run_notifies_assignees_of_tasks_due_soon_or_overdue_only()
    {
        await ArrangeAsync();
        await _fx.AddTaskAsync(_project, _owner, "Due today", assignee: _dev, due: Today);
        await _fx.AddTaskAsync(_project, _owner, "Due tomorrow", assignee: _dev, due: Today.AddDays(1));
        await _fx.AddTaskAsync(_project, _owner, "Late", assignee: _owner, due: Today.AddDays(-2));
        await _fx.AddTaskAsync(_project, _owner, "Next week", assignee: _dev, due: Today.AddDays(7));
        await _fx.AddTaskAsync(_project, _owner, "Late but done", TaskItemStatus.Done, assignee: _dev, due: Today.AddDays(-1));
        await _fx.AddTaskAsync(_project, _owner, "Late, unassigned", due: Today.AddDays(-1));

        var created = await _fx.DueDateNotifier().RunAsync();

        created.Should().Be(3);
        var all = await _fx.Db.Notifications.AsNoTracking().OrderBy(n => n.Message).ToListAsync();
        all.Select(n => (n.Message, n.Type)).Should().BeEquivalentTo(new[]
        {
            ("“Due today” is due today", NotificationType.DueSoon),
            ("“Due tomorrow” is due tomorrow", NotificationType.DueSoon),
            ("“Late” is overdue (was due Jun 13)", NotificationType.Overdue)
        });
        all.Single(n => n.Type == NotificationType.Overdue).UserId.Should().Be(_owner.Id);
        _fx.PushedNotifications.Should().HaveCount(3);
    }

    [Fact]
    public async Task Run_is_idempotent()
    {
        await ArrangeAsync();
        await _fx.AddTaskAsync(_project, _owner, "Due today", assignee: _dev, due: Today);

        (await _fx.DueDateNotifier().RunAsync()).Should().Be(1);
        (await _fx.DueDateNotifier().RunAsync()).Should().Be(0);

        (await _fx.Db.Notifications.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Due_soon_task_that_becomes_overdue_gets_a_second_reminder()
    {
        await ArrangeAsync();
        await _fx.AddTaskAsync(_project, _owner, "Slipping", assignee: _dev, due: Today);
        await _fx.DueDateNotifier().RunAsync();

        _fx.Clock.Advance(TimeSpan.FromDays(1));
        await _fx.DueDateNotifier().RunAsync();
        await _fx.DueDateNotifier().RunAsync();

        (await _fx.Db.Notifications.Select(n => n.Type).ToListAsync())
            .Should().BeEquivalentTo([NotificationType.DueSoon, NotificationType.Overdue]);
    }

    [Fact]
    public async Task Users_only_see_and_mark_their_own_notifications()
    {
        await ArrangeAsync();
        await _fx.AddTaskAsync(_project, _owner, "Mine", assignee: _dev, due: Today);
        await _fx.AddTaskAsync(_project, _owner, "Theirs", assignee: _owner, due: Today);
        await _fx.DueDateNotifier().RunAsync();
        var ownersNotification = await _fx.Db.Notifications.SingleAsync(n => n.UserId == _owner.Id);

        _fx.ActAs(_dev);
        var service = _fx.NotificationService();

        (await service.GetUnreadCountAsync()).Count.Should().Be(1);
        var page = await service.GetMineAsync(unreadOnly: false, new PageRequest());
        page.Items.Should().ContainSingle().Which.Message.Should().Contain("Mine");

        await FluentActions.Invoking(() => service.MarkReadAsync(ownersNotification.Id))
            .Should().ThrowAsync<NotFoundException>();

        await service.MarkReadAsync(page.Items[0].Id);
        (await service.GetUnreadCountAsync()).Count.Should().Be(0);
        (await service.GetMineAsync(unreadOnly: true, new PageRequest())).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Mark_all_read_only_touches_the_current_user()
    {
        await ArrangeAsync();
        await _fx.AddTaskAsync(_project, _owner, "A", assignee: _dev, due: Today);
        await _fx.AddTaskAsync(_project, _owner, "B", assignee: _dev, due: Today.AddDays(-3));
        await _fx.AddTaskAsync(_project, _owner, "C", assignee: _owner, due: Today);
        await _fx.DueDateNotifier().RunAsync();

        _fx.ActAs(_dev);
        (await _fx.NotificationService().MarkAllReadAsync()).Should().Be(2);

        (await _fx.Db.Notifications.CountAsync(n => n.ReadAtUtc == null)).Should().Be(1);
    }

    public void Dispose() => _fx.Dispose();
}
