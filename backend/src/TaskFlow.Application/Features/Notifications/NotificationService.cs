using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Common.Paging;
using TaskFlow.Domain.Entities;

namespace TaskFlow.Application.Features.Notifications;

public interface INotificationService
{
    Task<PagedResult<NotificationDto>> GetMineAsync(bool unreadOnly, PageRequest page, CancellationToken ct = default);
    Task<UnreadCountDto> GetUnreadCountAsync(CancellationToken ct = default);
    Task MarkReadAsync(long notificationId, CancellationToken ct = default);
    Task<int> MarkAllReadAsync(CancellationToken ct = default);
}

/// <summary>The current user's notifications. Other users' notifications are indistinguishable from missing ones.</summary>
public sealed class NotificationService(IApplicationDbContext db, ICurrentUserService currentUser, TimeProvider clock)
    : INotificationService
{
    public async Task<PagedResult<NotificationDto>> GetMineAsync(bool unreadOnly, PageRequest page, CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (unreadOnly)
        {
            query = query.Where(n => n.ReadAtUtc == null);
        }

        return await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Select(n => new NotificationDto(n.Id, n.Type, n.TaskId, n.ProjectId, n.Message, n.DueDate, n.CreatedAtUtc,
                n.ReadAtUtc != null))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<UnreadCountDto> GetUnreadCountAsync(CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        return new UnreadCountDto(await db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAtUtc == null, ct));
    }

    public async Task MarkReadAsync(long notificationId, CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        var notification = await db.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct)
                           ?? throw new NotFoundException("Notification", notificationId);

        notification.ReadAtUtc ??= clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> MarkAllReadAsync(CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        var now = clock.GetUtcNow().UtcDateTime;
        var unread = await db.Notifications.Where(n => n.UserId == userId && n.ReadAtUtc == null).ToListAsync(ct);
        foreach (var n in unread)
        {
            n.ReadAtUtc = now;
        }

        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    internal static NotificationDto ToDto(Notification n) =>
        new(n.Id, n.Type, n.TaskId, n.ProjectId, n.Message, n.DueDate, n.CreatedAtUtc, n.ReadAtUtc != null);
}
