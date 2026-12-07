using FluentAssertions;
using FluentValidation;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Paging;
using TaskFlow.Application.Features.Comments;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class ActivityServiceTests : IDisposable
{
    private readonly TestFixture _fx = new();
    private User _owner = null!;
    private User _member = null!;
    private Project _project = null!;

    private async Task ArrangeAsync()
    {
        _owner = await _fx.AddUserAsync("Owner");
        _member = await _fx.AddUserAsync("Member");
        _project = await _fx.AddProjectAsync("Board", _owner, _member);
        _fx.ActAs(_owner);
    }

    private List<ActivityLog> Logs() =>
        _fx.Db.ActivityLogs.OrderBy(a => a.Id).ToList();

    [Fact]
    public async Task Moving_a_task_to_another_column_is_recorded_but_reordering_is_not()
    {
        await ArrangeAsync();
        var task = await _fx.AddTaskAsync(_project, _owner, "Fix login");
        await _fx.AddTaskAsync(_project, _owner, "Other");

        await _fx.TaskService().MoveAsync(task.Id, new MoveTaskRequest(TaskItemStatus.Todo, 1));
        await _fx.TaskService().MoveAsync(task.Id, new MoveTaskRequest(TaskItemStatus.Done, 0));

        var logs = Logs();
        logs.Should().ContainSingle();
        logs[0].Type.Should().Be(ActivityType.TaskMoved);
        logs[0].Summary.Should().Be("moved “Fix login” from To do to Done");
        logs[0].ActorId.Should().Be(_owner.Id);
        logs[0].TaskId.Should().Be(task.Id);
    }

    [Fact]
    public async Task Creating_assigning_commenting_and_inviting_are_recorded()
    {
        await ArrangeAsync();
        var created = await _fx.TaskService().CreateAsync(_project.Id,
            new SaveTaskRequest("Write docs", null, TaskPriority.Low, null, null));
        _fx.Db.Tasks.Single(t => t.Id == created.Id).RowVersion = [0, 0, 0, 0, 0, 0, 0, 1]; // InMemory has no rowversion
        await _fx.Db.SaveChangesAsync();
        await _fx.TaskService().UpdateAsync(created.Id,
            new SaveTaskRequest("Write docs", null, TaskPriority.Low, null, _member.Id, RowVersion: "AAAAAAAAAAE="));
        await _fx.CommentService().AddAsync(created.Id, new CreateCommentRequest("On it"));
        var newcomer = await _fx.AddUserAsync("Newcomer");
        await _fx.ProjectService().AddMemberAsync(_project.Id, new AddMemberRequest(newcomer.Email));

        var logs = Logs();
        logs.Select(l => l.Type).Should().Equal(
            ActivityType.TaskCreated, ActivityType.TaskUpdated, ActivityType.TaskAssigned,
            ActivityType.CommentAdded, ActivityType.MemberAdded);
        logs.Single(l => l.Type == ActivityType.TaskAssigned).Summary.Should().Be("assigned “Write docs” to Member");
        logs.Should().OnlyContain(l => l.ProjectId == _project.Id);
    }

    [Fact]
    public async Task Feed_is_newest_first_and_paged()
    {
        await ArrangeAsync();
        for (var i = 0; i < 5; i++)
        {
            var log = ActivityLog.Create(_project.Id, _owner.Id, ActivityType.TaskUpdated, $"entry {i}");
            log.OccurredAtUtc = new DateTime(2025, 6, 1, 9, i, 0, DateTimeKind.Utc);
            _fx.Db.ActivityLogs.Add(log);
        }
        await _fx.Db.SaveChangesAsync();

        var page1 = await _fx.ActivityService().GetForProjectAsync(_project.Id, new PageRequest(1, 2));
        var page3 = await _fx.ActivityService().GetForProjectAsync(_project.Id, new PageRequest(3, 2));

        page1.Items.Select(a => a.Summary).Should().Equal("entry 4", "entry 3");
        page1.TotalCount.Should().Be(5);
        page1.TotalPages.Should().Be(3);
        page1.HasNextPage.Should().BeTrue();
        page3.Items.Select(a => a.Summary).Should().Equal("entry 0");
        page3.HasNextPage.Should().BeFalse();
        page1.Items[0].ActorName.Should().Be("Owner");
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Invalid_paging_is_rejected(int page, int pageSize)
    {
        await ArrangeAsync();

        var act = () => _fx.ActivityService().GetForProjectAsync(_project.Id, new PageRequest(page, pageSize));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Non_members_cannot_read_the_feed()
    {
        await ArrangeAsync();
        var outsider = await _fx.AddUserAsync("Outsider");
        _fx.ActAs(outsider);

        var act = () => _fx.ActivityService().GetForProjectAsync(_project.Id, new PageRequest());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    public void Dispose() => _fx.Dispose();
}
