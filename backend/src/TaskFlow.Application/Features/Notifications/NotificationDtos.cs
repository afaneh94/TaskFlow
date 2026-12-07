using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Notifications;

public sealed record NotificationDto(
    long Id,
    NotificationType Type,
    int TaskId,
    int ProjectId,
    string Message,
    DateOnly DueDate,
    DateTime CreatedAtUtc,
    bool IsRead);

public sealed record UnreadCountDto(int Count);

/// <summary>Pushes new notifications to the recipient's open sessions (SignalR in the API). Must not throw.</summary>
public interface INotificationPublisher
{
    Task NotificationCreatedAsync(int userId, NotificationDto notification, CancellationToken ct = default);
}
