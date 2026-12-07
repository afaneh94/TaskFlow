using TaskFlow.Domain.Enums;

namespace TaskFlow.Domain.Entities;

/// <summary>
/// In-app notification for one user about one task. (UserId, TaskId, Type, DueDate) is unique, which makes the
/// reminder job idempotent: re-running it - or running it on two instances at once - can't notify twice, while moving
/// a task's due date legitimately produces a new reminder.
/// </summary>
public class Notification
{
    public long Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int TaskId { get; set; }
    public TaskItem Task { get; set; } = null!;

    public int ProjectId { get; set; }
    public NotificationType Type { get; set; }
    public DateOnly DueDate { get; set; }
    public string Message { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
}
