# Architecture Decision Records

Short records of the decisions that shape TaskFlow: the context, the choice, what it costs, and what was rejected.
Format: [Michael Nygard's ADR template](https://cognitect.com/blog/2011/11/15/documenting-architecture-decisions).
An ADR is never edited to reverse it; a new ADR supersedes it.

| # | Decision | Status |
|---|----------|--------|
| [0001](0001-clean-architecture-with-a-central-access-guard.md) | Clean Architecture with one project-access guard in the Application layer | Accepted |
| [0002](0002-refresh-token-rotation-with-reuse-detection.md) | Short-lived access tokens in memory, rotating refresh tokens in an HttpOnly cookie | Accepted |
| [0003](0003-realtime-board-with-signalr.md) | Live board updates with SignalR, resync on reconnect | Accepted |
| [0004](0004-optimistic-concurrency-with-rowversion.md) | Optimistic concurrency on task edits with SQL Server `rowversion` | Accepted |
| [0005](0005-activity-log-in-the-same-unit-of-work.md) | Activity log written in the same unit of work as the change | Accepted |
| [0006](0006-idempotent-due-date-notifications.md) | In-process reminder job made idempotent by a unique index | Accepted |
| [0007](0007-integration-tests-against-real-sql-server.md) | Integration tests against real SQL Server, reset with Respawn | Accepted |
| [0008](0008-url-versioning-and-problem-details.md) | URL-segment API versioning and RFC 9457 ProblemDetails everywhere | Accepted |
