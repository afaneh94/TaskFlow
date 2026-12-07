using Microsoft.AspNetCore.SignalR;
using TaskFlow.Application.Features.Realtime;

namespace TaskFlow.Api.Realtime;

public sealed class SignalRBoardEventPublisher(
    IHubContext<BoardHub, IBoardClient> hub,
    ILogger<SignalRBoardEventPublisher> logger) : IBoardEventPublisher
{
    public Task TaskCreatedAsync(TaskChangedEvent e, CancellationToken ct = default) =>
        SendAsync(e.ProjectId, nameof(IBoardClient.TaskCreated), c => c.TaskCreated(e));

    public Task TaskUpdatedAsync(TaskChangedEvent e, CancellationToken ct = default) =>
        SendAsync(e.ProjectId, nameof(IBoardClient.TaskUpdated), c => c.TaskUpdated(e));

    public Task TaskMovedAsync(TaskChangedEvent e, CancellationToken ct = default) =>
        SendAsync(e.ProjectId, nameof(IBoardClient.TaskMoved), c => c.TaskMoved(e));

    public Task TaskDeletedAsync(TaskDeletedEvent e, CancellationToken ct = default) =>
        SendAsync(e.ProjectId, nameof(IBoardClient.TaskDeleted), c => c.TaskDeleted(e));

    public Task CommentAddedAsync(CommentAddedEvent e, CancellationToken ct = default) =>
        SendAsync(e.ProjectId, nameof(IBoardClient.CommentAdded), c => c.CommentAdded(e));

    private async Task SendAsync(int projectId, string eventName, Func<IBoardClient, Task> send)
    {
        try
        {
            await send(hub.Clients.Group(BoardHub.GroupName(projectId)));
        }
#pragma warning disable CA1031 // The change is already committed; a lost push must not turn into a failed request.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "Failed to publish {Event} for project {ProjectId}", eventName, projectId);
        }
    }
}
