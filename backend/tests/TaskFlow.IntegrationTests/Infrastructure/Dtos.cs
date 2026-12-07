namespace TaskFlow.IntegrationTests.Infrastructure;

// Deliberately separate from the API's own DTOs: the tests pin the wire contract, so an accidental rename in the
// application layer breaks a test instead of silently changing the JSON clients depend on.

public sealed record ProjectBody(int Id, string Name, string? Description, string MyRole, List<MemberBody> Members);

public sealed record MemberBody(int UserId, string Email, string DisplayName, string Role);

public sealed record TaskBody(
    int Id,
    int ProjectId,
    string Title,
    string Status,
    string Priority,
    DateOnly? DueDate,
    int Position,
    int? AssigneeId,
    string? AssigneeName,
    int CommentCount,
    bool IsOverdue,
    string RowVersion);

public sealed record CommentBody(int Id, int TaskId, int AuthorId, string AuthorName, string Body);

public sealed record PageBody<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages, bool HasNextPage);

public sealed record ActivityBody(long Id, string Type, string Summary, int? TaskId, int ActorId, string ActorName);

public sealed record NotificationBody(long Id, string Type, int TaskId, int ProjectId, string Message, bool IsRead);

public sealed record CountBody(int Count);
