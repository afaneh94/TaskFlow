using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Entities;

public class Comment : AuditableEntity
{
    public int TaskItemId { get; set; }
    public TaskItem TaskItem { get; set; } = null!;

    public int AuthorId { get; set; }
    public User Author { get; set; } = null!;

    public string Body { get; set; } = string.Empty;
}
