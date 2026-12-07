using FluentAssertions;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Features.Comments;
using TaskFlow.Domain.Enums;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class CommentAndDashboardServiceTests : IDisposable
{
    private readonly TestFixture _fx = new();

    [Fact]
    public async Task Members_can_comment_but_only_author_or_owner_can_delete()
    {
        var owner = await _fx.AddUserAsync("Owner");
        var bob = await _fx.AddUserAsync("Bob");
        var carol = await _fx.AddUserAsync("Carol");
        var project = await _fx.AddProjectAsync("Team", owner, bob, carol);
        var task = await _fx.AddTaskAsync(project, owner, "Discuss");

        _fx.ActAs(bob);
        var comment = await _fx.CommentService().AddAsync(task.Id, new CreateCommentRequest("  Looks good  "));
        comment.Body.Should().Be("Looks good");
        comment.AuthorName.Should().Be("Bob");

        _fx.ActAs(carol);
        await _fx.CommentService().Invoking(s => s.DeleteAsync(comment.Id)).Should().ThrowAsync<ForbiddenException>();

        _fx.ActAs(owner);
        await _fx.CommentService().DeleteAsync(comment.Id);
        _fx.Db.Comments.Should().BeEmpty();
    }

    [Fact]
    public async Task Dashboard_aggregates_only_the_users_projects()
    {
        var me = await _fx.AddUserAsync("Me");
        var other = await _fx.AddUserAsync("Other");
        var mine = await _fx.AddProjectAsync("Mine", me);
        var shared = await _fx.AddProjectAsync("Shared", other, me);
        var foreign = await _fx.AddProjectAsync("Foreign", other);

        var past = TestFixture.Today.AddDays(-2);
        await _fx.AddTaskAsync(mine, me, "Overdue & mine", assignee: me, due: past);
        await _fx.AddTaskAsync(mine, me, "Done", TaskItemStatus.Done, assignee: me, due: past);
        await _fx.AddTaskAsync(shared, other, "In review", TaskItemStatus.Review, assignee: other);
        await _fx.AddTaskAsync(shared, other, "Mine, no due date", TaskItemStatus.InProgress, assignee: me);
        await _fx.AddTaskAsync(foreign, other, "Invisible", assignee: other, due: past);
        _fx.ActAs(me);

        var dashboard = await _fx.DashboardService().GetAsync();

        dashboard.ProjectCount.Should().Be(2);
        dashboard.TotalTasks.Should().Be(4);
        dashboard.StatusCounts.Should().BeEquivalentTo(new[]
        {
            new { Status = TaskItemStatus.Todo, Count = 1 },
            new { Status = TaskItemStatus.InProgress, Count = 1 },
            new { Status = TaskItemStatus.Review, Count = 1 },
            new { Status = TaskItemStatus.Done, Count = 1 }
        });
        dashboard.OverdueCount.Should().Be(1);
        dashboard.OverdueTasks.Select(t => t.Title).Should().Equal("Overdue & mine");
        dashboard.MyTasks.Select(t => t.Title).Should().Equal("Overdue & mine", "Mine, no due date");
    }

    public void Dispose() => _fx.Dispose();
}
