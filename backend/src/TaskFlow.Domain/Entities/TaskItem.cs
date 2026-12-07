using TaskFlow.Domain.Common;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Domain.Entities;

/// <summary>A unit of work on a project's Kanban board. Named TaskItem to avoid clashing with System.Threading.Tasks.Task.</summary>
public class TaskItem : AuditableEntity
{
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public TaskItemStatus Status { get; set; } = TaskItemStatus.Todo;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public DateOnly? DueDate { get; set; }

    /// <summary>Zero-based order of the task inside its status column.</summary>
    public int Position { get; set; }

    public int? AssigneeId { get; set; }
    public User? Assignee { get; set; }

    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;

    public ICollection<Comment> Comments { get; set; } = new List<Comment>();

    /// <summary>SQL Server rowversion used for optimistic concurrency on edits.</summary>
    public byte[] RowVersion { get; set; } = [];

    public bool IsOverdue(DateOnly today) => DueDate is { } due && due < today && Status != TaskItemStatus.Done;
}
