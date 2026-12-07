using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Features.Notifications;
using TaskFlow.Application.Features.Realtime;

namespace TaskFlow.Api.Realtime;

/// <summary>Strongly typed client contract: method names are what the Angular client subscribes to.</summary>
public interface IBoardClient
{
    Task TaskCreated(TaskChangedEvent e);
    Task TaskUpdated(TaskChangedEvent e);
    Task TaskMoved(TaskChangedEvent e);
    Task TaskDeleted(TaskDeletedEvent e);
    Task CommentAdded(CommentAddedEvent e);

    /// <summary>Sent to the recipient's connections only (SignalR user = JWT "sub"), not to a project group.</summary>
    Task NotificationCreated(NotificationDto notification);
}

/// <summary>
/// Real-time board updates. Clients authenticate with the same JWT as the REST API (sent as the access_token query
/// parameter, which browsers require for WebSockets) and must ask to join a project's group; membership is checked
/// against the database before joining, so non-members can't subscribe to a board by guessing its id.
/// </summary>
[Authorize]
public sealed class BoardHub(IApplicationDbContext db, ILogger<BoardHub> logger) : Hub<IBoardClient>
{
    public const string Path = "/hubs/board";

    public static string GroupName(int projectId) => $"project:{projectId.ToString(CultureInfo.InvariantCulture)}";

    public async Task JoinProject(int projectId)
    {
        var userId = int.Parse(Context.UserIdentifier ?? throw new HubException("Not authenticated."), CultureInfo.InvariantCulture);

        var isMember = await db.ProjectMembers
            .AsNoTracking()
            .AnyAsync(m => m.ProjectId == projectId && m.UserId == userId, Context.ConnectionAborted);
        if (!isMember)
        {
            logger.LogInformation("User {UserId} denied joining board {ProjectId}", userId, projectId);
            // Same answer for "doesn't exist" and "not a member", like the REST API's 404.
            throw new HubException("Project not found.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(projectId), Context.ConnectionAborted);
    }

    public Task LeaveProject(int projectId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(projectId), Context.ConnectionAborted);
}
