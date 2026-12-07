# 0006. In-process reminder job made idempotent by a unique index

- Status: Accepted

## Context

Assignees should be told when a task is due soon (today or tomorrow) or overdue. The job runs repeatedly, may
overlap with a restart, and may run on more than one instance in the future. Sending the same reminder twice is
the main failure mode users would notice.

## Decision

- `DueDateNotificationJob` is a `BackgroundService` driven by `PeriodicTimer`
  (`Jobs:DueDateNotifications:IntervalSeconds`, default 300; `Enabled` switch). Each tick creates a **new DI scope**,
  so it gets its own `DbContext`, and catches and logs every exception, so a bad tick never kills the host.
- The work itself is in `DueDateNotifier` (Application layer), unit-tested with a fake `TimeProvider`.
- **Idempotency is enforced by the database**: unique index on `Notifications (UserId, TaskId, Type, DueDate)`.
  The notifier filters out existing keys first (the cheap, normal path). If a concurrent run wins the race, the
  insert's `DbUpdateException` is caught and logged, and the next tick simply finds nothing to do.
- `DueDate` is part of the key, so moving a task's due date produces a fresh reminder for the new date.
- New notifications are pushed over SignalR to the assignee (ADR 0003). The toolbar bell also polls the unread
  count every 60 seconds as a fallback.
- Metric `taskflow.notifications.created` counts created notifications.

## Consequences

- At most one notification of each type per assignee, task and due date, regardless of restarts or overlapping runs.
- With several API instances every instance runs the job. That is correct thanks to the index, but wasteful. A
  distributed lock or a dedicated worker would be the next step.
- Due dates are calendar dates evaluated in UTC, so "due tomorrow" is off by up to a day for users far from UTC.
  Per-user time zones would fix this.
- Batches are capped at 500 per tick, so a large backlog drains over several ticks instead of in one huge transaction.

## Alternatives considered

- **Hangfire / Quartz**: persistence, dashboards and clustering, but a heavy dependency for one recurring job.
- **SQL Agent job / Azure Function**: moves logic outside the codebase and test suite.
- **"Last run" watermark instead of a unique key**: fragile across clock changes and crashes mid-run.
