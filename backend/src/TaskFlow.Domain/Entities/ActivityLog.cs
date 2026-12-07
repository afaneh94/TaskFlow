using TaskFlow.Domain.Enums;

namespace TaskFlow.Domain.Entities;

/// <summary>
/// Append-only audit record of who did what in a project. Written in the same SaveChanges as the change it describes,
/// so the trail can't drift from the data. <see cref="TaskId"/> is deliberately not a foreign key: the entry must
/// survive the task being deleted.
/// </summary>
public class ActivityLog
{
    public long Id { get; set; }

    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public int ActorId { get; set; }
    public User Actor { get; set; } = null!;

    public ActivityType Type { get; set; }
    public int? TaskId { get; set; }

    /// <summary>Human-readable description rendered at write time, e.g. moved "Fix login" to Done.</summary>
    public string Summary { get; set; } = string.Empty;

    public DateTime OccurredAtUtc { get; set; }

    public const int SummaryMaxLength = 400;

    public static ActivityLog Create(int projectId, int actorId, ActivityType type, string summary, int? taskId = null) => new()
    {
        ProjectId = projectId,
        ActorId = actorId,
        Type = type,
        TaskId = taskId,
        Summary = summary.Length <= SummaryMaxLength ? summary : summary[..(SummaryMaxLength - 1)] + "…"
    };
}
