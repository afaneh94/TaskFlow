using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using TaskFlow.Application.Features.Notifications;

namespace TaskFlow.Api.Realtime;

public sealed class SignalRNotificationPublisher(
    IHubContext<BoardHub, IBoardClient> hub,
    ILogger<SignalRNotificationPublisher> logger) : INotificationPublisher
{
    public async Task NotificationCreatedAsync(int userId, NotificationDto notification, CancellationToken ct = default)
    {
        try
        {
            await hub.Clients.User(userId.ToString(CultureInfo.InvariantCulture)).NotificationCreated(notification);
        }
#pragma warning disable CA1031 // Best effort: the notification is stored and the bell polls the unread count.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "Failed to push notification {NotificationId} to user {UserId}", notification.Id, userId);
        }
    }
}
