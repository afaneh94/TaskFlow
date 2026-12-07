using TaskFlow.Application.Features.Comments;
using TaskFlow.Application.Features.Tasks;

namespace TaskFlow.Application.Features.Realtime;

/// <summary>A task was created, edited or moved. <see cref="ActorId"/> lets clients ignore their own echo.</summary>
public sealed record TaskChangedEvent(int ProjectId, int ActorId, TaskDto Task);

public sealed record TaskDeletedEvent(int ProjectId, int ActorId, int TaskId);

public sealed record CommentAddedEvent(int ProjectId, int ActorId, CommentDto Comment);

/// <summary>
/// Pushes board changes to everyone currently viewing the project. Implemented with SignalR in the API layer so the
/// application layer stays transport-agnostic. Called after the change is committed; implementations must not throw
/// (a missed push is recoverable by reloading, a failed request after a successful commit is not).
/// </summary>
public interface IBoardEventPublisher
{
    Task TaskCreatedAsync(TaskChangedEvent e, CancellationToken ct = default);
    Task TaskUpdatedAsync(TaskChangedEvent e, CancellationToken ct = default);
    Task TaskMovedAsync(TaskChangedEvent e, CancellationToken ct = default);
    Task TaskDeletedAsync(TaskDeletedEvent e, CancellationToken ct = default);
    Task CommentAddedAsync(CommentAddedEvent e, CancellationToken ct = default);
}
