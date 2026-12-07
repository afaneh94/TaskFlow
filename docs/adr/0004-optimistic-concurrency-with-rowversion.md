# 0004. Optimistic concurrency on task edits with SQL Server `rowversion`

- Status: Accepted

## Context

Two members editing the same task in the dialog would silently overwrite each other (last writer wins on every
field). Pessimistic locks would be wrong for a web UI, where a user may open a dialog and walk away.

## Decision

- `Tasks.RowVersion` is a SQL Server `rowversion`, mapped with `IsRowVersion()`, and exposed in `TaskDto` as base64.
- `PUT /tasks/{id}` **requires** `rowVersion`. The service compares it with the loaded entity up front (fast fail),
  then sets it as the property's `OriginalValue`, so the `UPDATE ... WHERE RowVersion = @original` also catches a
  write that lands between our read and our save. Either path ends as **409 Conflict** ProblemDetails.
- The dialog keeps the user's unsaved edits on 409 and shows a banner offering **Reload latest**, which fetches the
  current version, refills the form and adopts the new row version. It never merges automatically.
- **Drag-and-drop moves are last-writer-wins on purpose**: a move only changes status/position, conflicts are
  harmless, and the realtime refetch (ADR 0003) makes everyone converge within a second.

## Consequences

- Clients that don't send `rowVersion` on PUT get a 400. This is a breaking change for any old client, which is
  acceptable because the API is versioned (ADR 0008) and the SPA is the only client.
- EF InMemory doesn't generate row versions, so unit tests set them explicitly. The real behaviour, including the
  database-level check, is covered by integration tests on SQL Server.
- Renumbering siblings on a move bumps their row versions too. A dialog opened before a teammate's move will
  therefore get a 409 on save even if nobody edited that task's fields. This is conservative but safe.

## Alternatives considered

- **ETag / `If-Match` headers**: more RESTful. A body field is simpler for the SPA and for Swagger users, and the
  semantics are identical. Can be added later without changing the storage.
- **Field-level merge**: better UX, much more complexity. Not justified for short text fields.
- **`UpdatedAt` timestamp as the token**: coarser and clock-dependent; `rowversion` is maintained by the database.
