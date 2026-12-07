using TaskFlow.Domain.Common;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Domain.Entities;

public class Project : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public ICollection<ProjectMember> Members { get; set; } = new List<ProjectMember>();
    public ICollection<TaskItem> Tasks { get; set; } = new List<TaskItem>();

    public void AddMember(int userId, ProjectRole role) =>
        Members.Add(new ProjectMember { UserId = userId, Role = role, JoinedAtUtc = DateTime.UtcNow });
}
