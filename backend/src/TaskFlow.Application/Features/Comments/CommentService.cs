using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Common.Security;
using TaskFlow.Application.Features.Activity;
using TaskFlow.Application.Features.Realtime;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Comments;

public interface ICommentService
{
    Task<IReadOnlyList<CommentDto>> GetForTaskAsync(int taskId, CancellationToken ct = default);
    Task<CommentDto> AddAsync(int taskId, CreateCommentRequest request, CancellationToken ct = default);
    Task DeleteAsync(int commentId, CancellationToken ct = default);
}

public sealed class CommentService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    ProjectAccessGuard access,
    IValidator<CreateCommentRequest> validator,
    IBoardEventPublisher events) : ICommentService
{
    public async Task<IReadOnlyList<CommentDto>> GetForTaskAsync(int taskId, CancellationToken ct = default)
    {
        _ = await RequireTaskAccessAsync(taskId, ct);

        return await db.Comments
            .AsNoTracking()
            .Where(c => c.TaskItemId == taskId)
            .OrderBy(c => c.CreatedAtUtc)
            .Select(c => new CommentDto(c.Id, c.TaskItemId, c.AuthorId, c.Author.DisplayName, c.Body, c.CreatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<CommentDto> AddAsync(int taskId, CreateCommentRequest request, CancellationToken ct = default)
    {
        var task = await RequireTaskAccessAsync(taskId, ct);
        await validator.ValidateAndThrowAsync(request, ct);

        var comment = new Comment
        {
            TaskItemId = taskId,
            AuthorId = currentUser.UserId,
            Body = request.Body.Trim()
        };
        db.Comments.Add(comment);
        db.ActivityLogs.Add(ActivityLog.Create(task.ProjectId, currentUser.UserId, ActivityType.CommentAdded,
            $"commented on {ActivityText.Quote(task.Title)}", taskId));
        await db.SaveChangesAsync(ct);

        var authorName = await db.Users.Where(u => u.Id == comment.AuthorId).Select(u => u.DisplayName).FirstAsync(ct);
        var dto = new CommentDto(comment.Id, taskId, comment.AuthorId, authorName, comment.Body, comment.CreatedAtUtc);
        await events.CommentAddedAsync(new CommentAddedEvent(task.ProjectId, currentUser.UserId, dto), ct);
        return dto;
    }

    /// <summary>Authors can delete their own comments; project owners can moderate any comment.</summary>
    public async Task DeleteAsync(int commentId, CancellationToken ct = default)
    {
        var comment = await db.Comments
                          .Include(c => c.TaskItem)
                          .FirstOrDefaultAsync(c => c.Id == commentId, ct)
                      ?? throw new NotFoundException("Comment", commentId);

        ProjectRole role;
        try
        {
            role = await access.RequireMemberAsync(comment.TaskItem.ProjectId, ct);
        }
        catch (NotFoundException)
        {
            throw new NotFoundException("Comment", commentId);
        }

        if (comment.AuthorId != currentUser.UserId && role != ProjectRole.Owner)
        {
            throw new ForbiddenException("You can only delete your own comments.");
        }

        db.Comments.Remove(comment);
        await db.SaveChangesAsync(ct);
    }

    private async Task<TaskRef> RequireTaskAccessAsync(int taskId, CancellationToken ct)
    {
        var task = await db.Tasks
                       .Where(t => t.Id == taskId)
                       .Select(t => new TaskRef(t.ProjectId, t.Title))
                       .FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Task", taskId);

        try
        {
            await access.RequireMemberAsync(task.ProjectId, ct);
        }
        catch (NotFoundException)
        {
            throw new NotFoundException("Task", taskId);
        }

        return task;
    }

    private sealed record TaskRef(int ProjectId, string Title);
}
