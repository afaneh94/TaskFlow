using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Tasks;

/// <summary>Payload for creating or updating a task. On update, a null <see cref="Status"/> keeps the current column.</summary>
public sealed record SaveTaskRequest(
    string Title,
    string? Description,
    TaskPriority Priority,
    DateOnly? DueDate,
    int? AssigneeId,
    TaskItemStatus? Status = null);

/// <summary>Moves a task to <see cref="Status"/> at zero-based <see cref="Position"/> within that column.</summary>
public sealed record MoveTaskRequest(TaskItemStatus Status, int Position);

public sealed record TaskDto(
    int Id,
    int ProjectId,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateOnly? DueDate,
    int Position,
    int? AssigneeId,
    string? AssigneeName,
    int CreatedById,
    string CreatedByName,
    int CommentCount,
    bool IsOverdue,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
