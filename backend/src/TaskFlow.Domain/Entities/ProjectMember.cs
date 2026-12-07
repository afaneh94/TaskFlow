using TaskFlow.Domain.Enums;

namespace TaskFlow.Domain.Entities;

/// <summary>Join entity between users and projects, carrying the user's role in that project.</summary>
public class ProjectMember
{
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public ProjectRole Role { get; set; }
    public DateTime JoinedAtUtc { get; set; }
}
