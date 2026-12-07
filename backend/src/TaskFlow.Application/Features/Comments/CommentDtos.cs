namespace TaskFlow.Application.Features.Comments;

public sealed record CreateCommentRequest(string Body);

public sealed record CommentDto(int Id, int TaskId, int AuthorId, string AuthorName, string Body, DateTime CreatedAtUtc);
