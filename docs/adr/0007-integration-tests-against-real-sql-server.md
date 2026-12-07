# 0007. Integration tests against real SQL Server, reset with Respawn

- Status: Accepted

## Context

Unit tests run services on EF Core InMemory, which doesn't enforce unique indexes, `rowversion`, foreign keys,
cascades, or translate LINQ to SQL. Several features depend on exactly those behaviours: concurrency (0004),
idempotency (0006), refresh-token races (0002). Those features need tests against the real engine.

## Decision

- `TaskFlow.IntegrationTests` boots the real API in memory with `WebApplicationFactory<Program>` and talks to it
  over HTTP (plus a real SignalR client over the test server).
- **Database**: `TEST_SQL_CONNECTION` if set (CI uses a `mcr.microsoft.com/mssql/server:2022-latest` service
  container), else LocalDB. Each run creates a uniquely named database `TaskFlow_IT_{guid}`, applies the EF
  **migrations** (so migrations are tested too), and drops it when the run ends.
- **Isolation**: Respawn deletes all rows between tests (keeping `__EFMigrationsHistory`). This is much faster
  than recreating the schema. Tests in the collection run sequentially for this reason.
- Test configuration turns off the background job (tests call the notifier directly), raises the auth rate limit
  (one test lowers it to check 429), and uses an `https://` base address so `Secure` cookies are sent.

## Consequences

- Tests need SQL Server: LocalDB on Windows dev machines, a service container in CI. A dev machine without either
  can still run the unit tests.
- Sequential execution keeps the suite simple. At the current size it runs in well under a minute; parallel
  databases per collection would be the next step if it grows.
- These tests found a real bug: SignalR serialised enums as numbers, while REST used strings.

## Alternatives considered

- **Testcontainers**: self-contained, but needs a working Docker with ~2 GB for SQL Server on every dev machine.
  An environment variable supports both LocalDB and CI service containers without that requirement. Switching to
  Testcontainers later only changes the factory.
- **SQLite in-memory**: different SQL dialect, no `rowversion`. It would test the wrong database.
- **Transaction-per-test rollback**: breaks as soon as the code under test (or SignalR / the job) uses its own
  connection or transaction.
