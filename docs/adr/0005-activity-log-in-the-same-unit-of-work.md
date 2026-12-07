# 0005. Activity log written in the same unit of work as the change

- Status: Accepted

## Context

Teams want to see *who did what* on a board: created, edited, moved, deleted tasks, comments and membership
changes. The log must not drift from reality: an entry for a change that was rolled back, or a change with no entry.

## Decision

- An `ActivityLogs` table (`ProjectId`, `ActorId`, `Type`, `Summary`, optional `TaskId`, `OccurredAtUtc`),
  indexed for "latest first per project".
- Services add the `ActivityLog` row to the **same `DbContext` and the same `SaveChanges`** as the change itself,
  so both commit or neither does. The one exception is task creation: the new task's id is only known after the
  first save, so the entry is written by a second `SaveChanges` immediately after.
- The summary is rendered **at write time** ("moved “Fix login” from To do to In progress"), so the feed stays
  readable after the task is renamed or deleted.
- `TaskId` is deliberately **not a foreign key**: deleting a task must not delete or block its history.
- `GET /api/v1/projects/{id}/activity?page=&pageSize=` returns a `PagedResult` (members only). The board shows
  it in a side panel.

## Consequences

- No message broker or outbox is needed, and the log is consistent with the data by construction.
- For task creation, a crash between the two saves would leave a task with no "created" entry. This is a narrow
  window, accepted. An explicit transaction would close it at the cost of extra code in the hot path.
- Summaries are English text frozen at write time, so they can't be localised later without also storing
  structured data (type + parameters).
- Offset pagination degrades on very deep pages. Keyset pagination on `(OccurredAtUtc, Id)` is the upgrade path.

## Alternatives considered

- **EF `SaveChanges` interceptor / change-tracker diffing**: automatic, but produces low-level field diffs instead of
  meaningful events, and needs the actor and project context threaded through anyway.
- **Domain events + outbox + async consumer**: the right shape if other systems consume the events. Overkill here.
- **SQL Server temporal tables / CDC**: good for audit, poor for a human-readable feed.
