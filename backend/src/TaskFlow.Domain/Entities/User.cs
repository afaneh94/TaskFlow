using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Entities;

public class User : AuditableEntity
{
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;

    public ICollection<ProjectMember> Memberships { get; set; } = new List<ProjectMember>();
}
