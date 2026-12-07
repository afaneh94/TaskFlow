using FluentAssertions;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Features.Comments;
using TaskFlow.Application.Features.Realtime;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Domain.Enums;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class BoardEventTests : IDisposable
{
    private readonly TestFixture _fx = new();

    [Fact]
    public async Task Successful_changes_publish_one_event_each_to_the_project()
    {
        var owner = await _fx.AddUserAsync("Owner");
        var project = await _fx.AddProjectAsync("Board", owner);
        _fx.ActAs(owner);
        var existing = await _fx.AddTaskAsync(project, owner, "Existing");

        var created = await _fx.TaskService().CreateAsync(project.Id, new SaveTaskRequest("New", null, TaskPriority.Low, null, null));
        await _fx.TaskService().MoveAsync(existing.Id, new MoveTaskRequest(TaskItemStatus.Done, 0));
        await _fx.CommentService().AddAsync(existing.Id, new CreateCommentRequest("Done!"));
        await _fx.TaskService().DeleteAsync(created.Id);

        _fx.Events.Published.Select(e => e.Name).Should().Equal("TaskCreated", "TaskMoved", "CommentAdded", "TaskDeleted");
        _fx.Events.Published.Should().OnlyContain(e => e.ProjectId == project.Id);
        _fx.Events.Published[1].Payload.Should().BeOfType<TaskChangedEvent>()
            .Which.Task.Status.Should().Be(TaskItemStatus.Done);
        ((TaskChangedEvent)_fx.Events.Published[0].Payload).ActorId.Should().Be(owner.Id);
    }

    [Fact]
    public async Task Rejected_changes_publish_nothing()
    {
        var owner = await _fx.AddUserAsync("Owner");
        var outsider = await _fx.AddUserAsync("Outsider");
        var project = await _fx.AddProjectAsync("Board", owner);
        var task = await _fx.AddTaskAsync(project, owner, "Private");
        _fx.ActAs(outsider);

        var act = () => _fx.TaskService().MoveAsync(task.Id, new MoveTaskRequest(TaskItemStatus.Done, 0));

        await act.Should().ThrowAsync<NotFoundException>();
        _fx.Events.Published.Should().BeEmpty();
    }

    public void Dispose() => _fx.Dispose();
}
