using FluentAssertions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class TaskServiceTests : IDisposable
{
    private readonly TestFixture _fx = new();
    private User _owner = null!;
    private Project _project = null!;

    private async Task ArrangeBoardAsync()
    {
        _owner = await _fx.AddUserAsync("Owner");
        _project = await _fx.AddProjectAsync("Board", _owner);
        _fx.ActAs(_owner);

        await _fx.AddTaskAsync(_project, _owner, "T1");
        await _fx.AddTaskAsync(_project, _owner, "T2");
        await _fx.AddTaskAsync(_project, _owner, "T3");
        await _fx.AddTaskAsync(_project, _owner, "P1", TaskItemStatus.InProgress);
        await _fx.AddTaskAsync(_project, _owner, "P2", TaskItemStatus.InProgress);
    }

    private int IdOf(string title) => _fx.Db.Tasks.Single(t => t.Title == title).Id;

    [Fact]
    public async Task Create_appends_task_to_the_end_of_its_column()
    {
        await ArrangeBoardAsync();

        var created = await _fx.TaskService().CreateAsync(_project.Id,
            new SaveTaskRequest("T4", null, TaskPriority.High, null, _owner.Id));

        created.Status.Should().Be(TaskItemStatus.Todo);
        created.Position.Should().Be(3);
        created.AssigneeName.Should().Be("Owner");
        created.CreatedByName.Should().Be("Owner");
    }

    [Fact]
    public async Task Create_with_assignee_outside_the_project_throws_validation_exception()
    {
        await ArrangeBoardAsync();
        var outsider = await _fx.AddUserAsync("Outsider");

        var act = () => _fx.TaskService().CreateAsync(_project.Id,
            new SaveTaskRequest("Nope", null, TaskPriority.Low, null, outsider.Id));

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle(e => e.PropertyName == "AssigneeId");
    }

    [Fact]
    public async Task Move_to_another_column_inserts_at_position_and_renumbers_both_columns()
    {
        await ArrangeBoardAsync();

        var moved = await _fx.TaskService().MoveAsync(IdOf("T1"), new MoveTaskRequest(TaskItemStatus.InProgress, 1));

        moved.Status.Should().Be(TaskItemStatus.InProgress);
        moved.Position.Should().Be(1);
        _fx.Column(_project, TaskItemStatus.InProgress).Should().Equal("P1", "T1", "P2");
        _fx.Column(_project, TaskItemStatus.Todo).Should().Equal("T2", "T3");
        _fx.Db.Tasks.Where(t => t.Status == TaskItemStatus.Todo).Select(t => t.Position)
            .Should().BeEquivalentTo([0, 1]);
    }

    [Fact]
    public async Task Move_within_the_same_column_reorders_tasks()
    {
        await ArrangeBoardAsync();

        await _fx.TaskService().MoveAsync(IdOf("T3"), new MoveTaskRequest(TaskItemStatus.Todo, 0));

        _fx.Column(_project, TaskItemStatus.Todo).Should().Equal("T3", "T1", "T2");
    }

    [Fact]
    public async Task Move_with_position_beyond_column_length_appends_to_end()
    {
        await ArrangeBoardAsync();

        var moved = await _fx.TaskService().MoveAsync(IdOf("T2"), new MoveTaskRequest(TaskItemStatus.Done, 99));

        moved.Position.Should().Be(0);
        _fx.Column(_project, TaskItemStatus.Done).Should().Equal("T2");
        _fx.Column(_project, TaskItemStatus.Todo).Should().Equal("T1", "T3");
    }

    [Fact]
    public async Task Delete_closes_the_gap_in_the_column()
    {
        await ArrangeBoardAsync();

        await _fx.TaskService().DeleteAsync(IdOf("T1"));

        var positions = _fx.Db.Tasks
            .Where(t => t.Status == TaskItemStatus.Todo)
            .OrderBy(t => t.Position)
            .Select(t => new { t.Title, t.Position })
            .ToList();
        positions.Should().Equal(new { Title = "T2", Position = 0 }, new { Title = "T3", Position = 1 });
    }

    [Fact]
    public async Task Task_endpoints_return_not_found_for_non_members()
    {
        await ArrangeBoardAsync();
        var outsider = await _fx.AddUserAsync("Outsider");
        _fx.ActAs(outsider);
        var service = _fx.TaskService();

        await service.Invoking(s => s.GetByProjectAsync(_project.Id)).Should().ThrowAsync<NotFoundException>();
        await service.Invoking(s => s.GetByIdAsync(IdOf("T1"))).Should().ThrowAsync<NotFoundException>();
        await service.Invoking(s => s.MoveAsync(IdOf("T1"), new MoveTaskRequest(TaskItemStatus.Done, 0)))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Overdue_flag_ignores_done_tasks_and_future_due_dates()
    {
        await ArrangeBoardAsync();
        var yesterday = TestFixture.Today.AddDays(-1);
        await _fx.AddTaskAsync(_project, _owner, "Late", due: yesterday);
        await _fx.AddTaskAsync(_project, _owner, "Late but done", TaskItemStatus.Done, due: yesterday);
        await _fx.AddTaskAsync(_project, _owner, "Future", due: TestFixture.Today.AddDays(3));

        var tasks = await _fx.TaskService().GetByProjectAsync(_project.Id);

        tasks.Where(t => t.IsOverdue).Select(t => t.Title).Should().Equal("Late");
    }

    [Fact]
    public async Task Update_with_current_row_version_saves_changes()
    {
        await ArrangeBoardAsync();
        var current = await _fx.TaskService().GetByIdAsync(IdOf("T1"));

        var updated = await _fx.TaskService().UpdateAsync(current.Id,
            new SaveTaskRequest("T1 renamed", null, TaskPriority.Critical, null, null, RowVersion: current.RowVersion));

        updated.Title.Should().Be("T1 renamed");
        updated.Priority.Should().Be(TaskPriority.Critical);
    }

    [Fact]
    public async Task Update_with_stale_row_version_throws_conflict()
    {
        await ArrangeBoardAsync();
        var stale = Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 0, 0, 0, 9 });

        var act = () => _fx.TaskService().UpdateAsync(IdOf("T1"),
            new SaveTaskRequest("Lost update", null, TaskPriority.Low, null, null, RowVersion: stale));

        await act.Should().ThrowAsync<ConflictException>();
        _fx.Db.Tasks.AsNoTracking().Single(t => t.Title == "T1").Should().NotBeNull();
    }

    [Fact]
    public async Task Update_without_row_version_is_rejected()
    {
        await ArrangeBoardAsync();

        var act = () => _fx.TaskService().UpdateAsync(IdOf("T1"),
            new SaveTaskRequest("No version", null, TaskPriority.Low, null, null));

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle(e => e.PropertyName == "RowVersion");
    }

    public void Dispose() => _fx.Dispose();
}
