using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Common.Security;
using TaskFlow.Application.Features.Activity;
using TaskFlow.Application.Features.Realtime;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Tasks;

public interface ITaskService
{
    Task<IReadOnlyList<TaskDto>> GetByProjectAsync(int projectId, CancellationToken ct = default);
    Task<TaskDto> GetByIdAsync(int taskId, CancellationToken ct = default);
    Task<TaskDto> CreateAsync(int projectId, SaveTaskRequest request, CancellationToken ct = default);
    Task<TaskDto> UpdateAsync(int taskId, SaveTaskRequest request, CancellationToken ct = default);
    Task<TaskDto> MoveAsync(int taskId, MoveTaskRequest request, CancellationToken ct = default);
    Task DeleteAsync(int taskId, CancellationToken ct = default);
}

public sealed class TaskService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    ProjectAccessGuard access,
    TimeProvider clock,
    IValidator<SaveTaskRequest> saveValidator,
    IValidator<MoveTaskRequest> moveValidator,
    IBoardEventPublisher events) : ITaskService
{
    public async Task<IReadOnlyList<TaskDto>> GetByProjectAsync(int projectId, CancellationToken ct = default)
    {
        await access.RequireMemberAsync(projectId, ct);

        var query = db.Tasks
            .Where(t => t.ProjectId == projectId)
            .OrderBy(t => t.Status)
            .ThenBy(t => t.Position);

        return await ProjectToDto(query, Today()).ToListAsync(ct);
    }

    public async Task<TaskDto> GetByIdAsync(int taskId, CancellationToken ct = default)
    {
        await LoadAuthorizedTaskAsync(taskId, ct);

        return await ProjectToDto(db.Tasks.Where(t => t.Id == taskId), Today()).FirstAsync(ct);
    }

    public async Task<TaskDto> CreateAsync(int projectId, SaveTaskRequest request, CancellationToken ct = default)
    {
        await access.RequireMemberAsync(projectId, ct);
        await saveValidator.ValidateAndThrowAsync(request, ct);
        await EnsureAssigneeIsMemberAsync(projectId, request.AssigneeId, ct);

        var status = request.Status ?? TaskItemStatus.Todo;
        var nextPosition = await db.Tasks
            .Where(t => t.ProjectId == projectId && t.Status == status)
            .CountAsync(ct);

        var task = new TaskItem
        {
            ProjectId = projectId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            Priority = request.Priority,
            DueDate = request.DueDate,
            AssigneeId = request.AssigneeId,
            Status = status,
            Position = nextPosition,
            CreatedById = currentUser.UserId
        };

        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);

        // Second statement because the task id is database-generated and the log deliberately has no FK to Tasks.
        db.ActivityLogs.Add(ActivityLog.Create(projectId, currentUser.UserId, ActivityType.TaskCreated,
            $"created {ActivityText.Quote(task.Title)} in {ActivityText.Status(task.Status)}", task.Id));
        await db.SaveChangesAsync(ct);

        var created = await GetByIdAsync(task.Id, ct);
        await events.TaskCreatedAsync(new TaskChangedEvent(projectId, currentUser.UserId, created), ct);
        return created;
    }

    public async Task<TaskDto> UpdateAsync(int taskId, SaveTaskRequest request, CancellationToken ct = default)
    {
        var task = await LoadAuthorizedTaskAsync(taskId, ct);
        await saveValidator.ValidateAndThrowAsync(request, ct);
        if (!RowVersions.TryDecode(request.RowVersion, out var clientVersion))
        {
            throw ValidationErrors.For(nameof(SaveTaskRequest.RowVersion), "Row version is required when updating a task.");
        }

        // Optimistic concurrency, two layers: fail fast if the client's copy is already stale, and make EF put the
        // client's version in the UPDATE's WHERE clause so a write that lands in between is caught by SQL Server
        // (DbUpdateConcurrencyException -> 409).
        if (!task.RowVersion.AsSpan().SequenceEqual(clientVersion))
        {
            throw new ConflictException("This task was changed by someone else. Reload it and try again.");
        }

        db.Entry(task).Property(t => t.RowVersion).OriginalValue = clientVersion;
        await EnsureAssigneeIsMemberAsync(task.ProjectId, request.AssigneeId, ct);

        task.Title = request.Title.Trim();
        task.Description = request.Description?.Trim();
        task.Priority = request.Priority;
        task.DueDate = request.DueDate;
        var previousAssigneeId = task.AssigneeId;
        task.AssigneeId = request.AssigneeId;
        RecordActivity(task, ActivityType.TaskUpdated, $"updated {ActivityText.Quote(task.Title)}");

        if (previousAssigneeId != task.AssigneeId)
        {
            await RecordAssignmentAsync(task, ct);
        }

        if (request.Status is { } newStatus && newStatus != task.Status)
        {
            RecordMove(task, task.Status, newStatus);

            // Changing column from the edit form appends the task to the end of the new column.
            await PlaceTaskAsync(task, newStatus, targetPosition: null, ct);
        }

        await db.SaveChangesAsync(ct);
        var updated = await GetByIdAsync(taskId, ct);
        await events.TaskUpdatedAsync(new TaskChangedEvent(updated.ProjectId, currentUser.UserId, updated), ct);
        return updated;
    }

    public async Task<TaskDto> MoveAsync(int taskId, MoveTaskRequest request, CancellationToken ct = default)
    {
        var task = await LoadAuthorizedTaskAsync(taskId, ct);
        await moveValidator.ValidateAndThrowAsync(request, ct);

        if (task.Status != request.Status)
        {
            // Reordering inside a column is too noisy for the audit trail; column changes are recorded.
            RecordMove(task, task.Status, request.Status);
        }

        await PlaceTaskAsync(task, request.Status, request.Position, ct);
        await db.SaveChangesAsync(ct);

        var moved = await GetByIdAsync(taskId, ct);
        await events.TaskMovedAsync(new TaskChangedEvent(moved.ProjectId, currentUser.UserId, moved), ct);
        return moved;
    }

    public async Task DeleteAsync(int taskId, CancellationToken ct = default)
    {
        var task = await LoadAuthorizedTaskAsync(taskId, ct);

        db.Tasks.Remove(task);
        RecordActivity(task, ActivityType.TaskDeleted, $"deleted {ActivityText.Quote(task.Title)}");

        // Close the gap left in the column.
        var remaining = await db.Tasks
            .Where(t => t.ProjectId == task.ProjectId && t.Status == task.Status && t.Id != task.Id)
            .OrderBy(t => t.Position)
            .ToListAsync(ct);
        Renumber(remaining);

        await db.SaveChangesAsync(ct);
        await events.TaskDeletedAsync(new TaskDeletedEvent(task.ProjectId, currentUser.UserId, taskId), ct);
    }

    /// <summary>
    /// Removes the task from its current column and inserts it into <paramref name="targetStatus"/> at
    /// <paramref name="targetPosition"/> (clamped; null = end), then renumbers both columns to 0..n-1.
    /// </summary>
    private async Task PlaceTaskAsync(TaskItem task, TaskItemStatus targetStatus, int? targetPosition, CancellationToken ct)
    {
        var sourceStatus = task.Status;

        var affected = await db.Tasks
            .Where(t => t.ProjectId == task.ProjectId
                        && t.Id != task.Id
                        && (t.Status == sourceStatus || t.Status == targetStatus))
            .ToListAsync(ct);

        var targetColumn = affected
            .Where(t => t.Status == targetStatus)
            .OrderBy(t => t.Position).ThenBy(t => t.Id)
            .ToList();

        var index = Math.Clamp(targetPosition ?? targetColumn.Count, 0, targetColumn.Count);
        targetColumn.Insert(index, task);
        task.Status = targetStatus;
        Renumber(targetColumn);

        if (sourceStatus != targetStatus)
        {
            Renumber(affected
                .Where(t => t.Status == sourceStatus)
                .OrderBy(t => t.Position).ThenBy(t => t.Id));
        }
    }

    private void RecordActivity(TaskItem task, ActivityType type, string summary) =>
        db.ActivityLogs.Add(ActivityLog.Create(task.ProjectId, currentUser.UserId, type, summary, task.Id));

    private void RecordMove(TaskItem task, TaskItemStatus from, TaskItemStatus to) =>
        RecordActivity(task, ActivityType.TaskMoved,
            $"moved {ActivityText.Quote(task.Title)} from {ActivityText.Status(from)} to {ActivityText.Status(to)}");

    private async Task RecordAssignmentAsync(TaskItem task, CancellationToken ct)
    {
        if (task.AssigneeId is not { } assigneeId)
        {
            RecordActivity(task, ActivityType.TaskAssigned, $"unassigned {ActivityText.Quote(task.Title)}");
            return;
        }

        var name = await db.Users.Where(u => u.Id == assigneeId).Select(u => u.DisplayName).FirstAsync(ct);
        RecordActivity(task, ActivityType.TaskAssigned, $"assigned {ActivityText.Quote(task.Title)} to {name}");
    }

    private static void Renumber(IEnumerable<TaskItem> orderedColumn)
    {
        var position = 0;
        foreach (var item in orderedColumn)
        {
            if (item.Position != position)
            {
                item.Position = position;
            }
            position++;
        }
    }

    private async Task<TaskItem> LoadAuthorizedTaskAsync(int taskId, CancellationToken ct)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Task", taskId);

        try
        {
            await access.RequireMemberAsync(task.ProjectId, ct);
        }
        catch (NotFoundException)
        {
            // Hide the task itself (not just the project) from non-members.
            throw new NotFoundException("Task", taskId);
        }

        return task;
    }

    private async Task EnsureAssigneeIsMemberAsync(int projectId, int? assigneeId, CancellationToken ct)
    {
        if (assigneeId is null)
        {
            return;
        }

        var isMember = await db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == assigneeId, ct);
        if (!isMember)
        {
            throw ValidationErrors.For(nameof(SaveTaskRequest.AssigneeId), "Assignee must be a member of the project.");
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// <summary>Server-side projection: only needed columns are read and comments are counted, not loaded.</summary>
    private static IQueryable<TaskDto> ProjectToDto(IQueryable<TaskItem> query, DateOnly today) =>
        query.AsNoTracking().Select(t => new TaskDto(
            t.Id,
            t.ProjectId,
            t.Title,
            t.Description,
            t.Status,
            t.Priority,
            t.DueDate,
            t.Position,
            t.AssigneeId,
            t.Assignee != null ? t.Assignee.DisplayName : null,
            t.CreatedById,
            t.CreatedBy.DisplayName,
            t.Comments.Count,
            t.DueDate != null && t.DueDate < today && t.Status != TaskItemStatus.Done,
            t.CreatedAtUtc,
            t.UpdatedAtUtc,
            RowVersions.Encode(t.RowVersion)));
}
