# 0003. Live board updates with SignalR, resync on reconnect

- Status: Accepted

## Context

Several people work on the same board. Without push updates, users act on stale cards (moving a task someone
else already deleted, overwriting edits). Polling every few seconds per open board would be wasteful and still laggy.

## Decision

- One hub, `/hubs/board`, with a **typed client** (`IBoardClient`: `TaskCreated`, `TaskUpdated`, `TaskMoved`,
  `TaskDeleted`, `CommentAdded`, `NotificationCreated`).
- **Auth**: browsers can't set headers on WebSockets, so the JWT is accepted from the `access_token` query
  string **only for `/hubs/*` paths**. The user id comes from the `sub` claim (`SubjectUserIdProvider`).
- **Authorization**: `JoinProject(projectId)` checks membership against the database before adding the connection
  to the `project:{id}` group. Non-members get a `HubException` with the same "not found" wording as the REST API.
- **Publishing** sits behind `IBoardEventPublisher` / `INotificationPublisher` (Application layer). Services publish
  **after** `SaveChanges` succeeds, so clients never see a change that was rolled back. The Api project implements
  them with `IHubContext`.
- **Client**: `@microsoft/signalr` with automatic reconnect. Creates and edits carry the full task DTO and are merged
  in place. Moves and deletes renumber sibling positions on the server, so the board **refetches** (debounced)
  instead of replaying the ordering logic. After any reconnect the board refetches too (`resynced$`), because
  events sent while disconnected are lost. Notifications are delivered to `Clients.User(id)`.

## Consequences

- Publishing is fire-and-forget after commit: if the process dies between commit and publish, clients miss one
  event until their next refetch. Acceptable for a board; not acceptable for, say, payments.
- **Single instance only.** Scaling out needs a backplane (Redis or Azure SignalR Service). This is not configured.
- A member removed from a project stays in the SignalR group until that connection reconnects. They receive
  events but can't act on them, since every REST call re-checks membership. Fixing this needs a connection-to-user map.
- Tokens in query strings can appear in access logs. Request logging records the path, not the query string, but
  reverse-proxy logs should also be configured to drop it.

## Alternatives considered

- **Polling**: simplest, but N clients × interval in load, and still laggy.
- **Server-Sent Events**: one-way only, and no built-in groups or reconnect handling on the server.
- **Sending a full board snapshot per event**: simpler client, more bandwidth. Targeted events plus refetch for the
  ordering cases is the middle ground.
