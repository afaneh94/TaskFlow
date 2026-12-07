# TaskFlow

[![CI](https://github.com/afaneh94/TaskFlow/actions/workflows/ci.yml/badge.svg)](https://github.com/afaneh94/TaskFlow/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white)
![EF Core](https://img.shields.io/badge/EF%20Core-9-512BD4)
![SQL Server](https://img.shields.io/badge/SQL%20Server-2022-CC2927?logo=microsoftsqlserver&logoColor=white)
![Angular](https://img.shields.io/badge/Angular-19-DD0031?logo=angular&logoColor=white)
![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)

**Team project & task management with live Kanban boards**, built with **ASP.NET Core 9**, **Angular 19** and **SQL Server**.

Teams create projects, invite members and move tasks across a drag-and-drop board (**To do → In progress → Review → Done**).
Changes appear on teammates' boards immediately. Every action is recorded in an activity feed, assignees are
reminded about due and overdue tasks, and edits that would overwrite someone else's work are caught instead of lost.

---

## Contents

- [Engineering highlights](#engineering-highlights)
- [Features](#features)
- [Architecture](#architecture)
- [Data model](#data-model)
- [API](#api)
- [Getting started](#getting-started)
- [Testing strategy](#testing-strategy)
- [Observability](#observability)
- [Security](#security)
- [Design decisions & trade-offs](#design-decisions--trade-offs)
- [What I'd do next for production](#what-id-do-next-for-production)
- [Project structure](#project-structure)

## Engineering highlights

- **Three-layer test pyramid.** There are 56 unit tests, 39 API integration tests and 39 Angular unit tests, plus a two-user Playwright
  journey. The integration tests boot the real API against **real SQL Server**: a fresh database per run, migrations applied,
  Respawn between tests. They cover HTTP, cookies, ProblemDetails, rowversion conflicts, unique-index idempotency and
  SignalR. ([ADR 0007](docs/adr/0007-integration-tests-against-real-sql-server.md))
- **Session security.** Access tokens last 15 minutes and are held in memory. Refresh tokens are kept in an HttpOnly, SameSite=Strict cookie,
  **rotated on every use**, and **replaying an old token revokes the whole session family**. Only SHA-256 hashes are stored.
  The SPA refreshes transparently on 401, and parallel 401s share a single refresh. ([ADR 0002](docs/adr/0002-refresh-token-rotation-with-reuse-detection.md))
- **Realtime collaboration.** A SignalR hub carries JWT auth, a membership check before joining a project group, typed events published
  only after commit, and a client that resyncs after reconnect. ([ADR 0003](docs/adr/0003-realtime-board-with-signalr.md))
- **No lost updates.** SQL Server `rowversion` optimistic concurrency → 409 → the dialog keeps your edits and offers
  "Reload latest". ([ADR 0004](docs/adr/0004-optimistic-concurrency-with-rowversion.md))
- **Operability.** Serilog structured logs (JSON outside development), correlation IDs on every response and log event,
  OpenTelemetry traces and metrics (OTLP when configured), and `/health/live` plus `/health/ready` probes. ProblemDetails carry `traceId`.
- **Idempotent background work.** A `PeriodicTimer` job uses a scoped `DbContext` per tick and relies on a database
  unique index, not on hope. ([ADR 0006](docs/adr/0006-idempotent-due-date-notifications.md))
- **Build hygiene.** Central package management, warnings as errors, `latest-recommended` analyzers, strict TypeScript
  (`noUncheckedIndexedAccess`, strict templates), and ESLint with angular-eslint (including template accessibility rules).
- **Delivery.** GitHub Actions CI (backend against a SQL Server service container, frontend, Docker images), CodeQL,
  Dependabot. Both images are multi-stage, run as **non-root** and have health checks.
- **Decisions are written down**: [8 ADRs](docs/adr/README.md) with context, consequences and rejected alternatives.

## Features

**Authentication**: register / sign in (BCrypt), silent session restore on reload, sign out (server-side revocation),
rate limiting on the anonymous auth endpoints.

**Projects and membership**: owners invite registered users by email and remove members (their tasks get unassigned).
Non-members get **404** (a project's existence isn't revealed); members attempting owner-only actions get **403**.

**Kanban board**
- Drag-and-drop within and between columns (Angular CDK) with an optimistic UI; the server renumbers positions.
- **Live updates** from teammates, a connection-state indicator, and an automatic resync after reconnecting.
- Task dialog with priority, due date, assignee and comments. A **409 conflict banner** appears if someone else saved first.
- An **activity panel** (paginated) shows who created, edited, moved, assigned or deleted tasks, commented, or changed membership.

**Notifications**: a background job creates *due soon* (due today/tomorrow) and *overdue* notifications for
assignees. They are pushed live and shown on a toolbar bell with an unread count, and can be marked read individually or all at once.

**Dashboard**: projects, open/overdue counts, completion rate, your assignments.

**Reporting**: SQL view and stored procedure in [`database/`](database/README.md).

## Architecture

Clean Architecture: dependencies point inward, and the domain has no framework dependencies.
([ADR 0001](docs/adr/0001-clean-architecture-with-a-central-access-guard.md))

```mermaid
flowchart LR
    subgraph Browser["Angular 19 SPA"]
        UI[Board / dialogs / bell / activity panel]
        AUTHS[AuthService<br/>in-memory access token]
        INT[Interceptor<br/>bearer + refresh-on-401]
        RT[RealtimeService<br/>SignalR client]
        UI --> AUTHS
        UI --> INT
        UI --> RT
    end

    subgraph Api["TaskFlow.Api"]
        PIPE[Correlation ID → security headers → request logging<br/>→ ProblemDetails → CORS → rate limit → JWT]
        CTRL[Controllers /api/v1]
        HUB[BoardHub /hubs/board]
        JOB[DueDateNotificationJob<br/>PeriodicTimer]
        PUB[SignalR publishers]
        HC[/health/live, /health/ready/]
    end

    subgraph App["TaskFlow.Application"]
        SVC[Services: Auth, Projects, Tasks,<br/>Comments, Activity, Notifications, Dashboard]
        GUARD[ProjectAccessGuard]
        IFACE[[IApplicationDbContext, IBoardEventPublisher,<br/>INotificationPublisher, IJwtTokenGenerator]]
    end

    subgraph Infra["TaskFlow.Infrastructure"]
        EF[AppDbContext · EF Core 9<br/>migrations, rowversion]
        JWT[JWT + BCrypt]
    end

    SQL[(SQL Server)]
    OTLP[(OTLP collector<br/>optional)]

    INT -- "REST + Bearer" --> PIPE --> CTRL --> SVC
    AUTHS -- "refresh cookie" --> PIPE
    RT <-- "WebSocket + access_token" --> HUB
    HUB --> GUARD
    SVC --> GUARD
    SVC --> IFACE
    JOB --> SVC
    PUB -. implements .-> IFACE
    PUB --> HUB
    Infra -. implements .-> IFACE
    EF --> SQL
    HC --> SQL
    Api -. traces / metrics .-> OTLP
```

| Project | Responsibility |
|---------|----------------|
| `TaskFlow.Domain` | Entities and enums. No dependencies. |
| `TaskFlow.Application` | Use-case services, DTOs, validators, `ProjectAccessGuard`, paging, metrics, abstractions |
| `TaskFlow.Infrastructure` | EF Core context, configurations, migrations, JWT, BCrypt, seeding |
| `TaskFlow.Api` | Controllers, SignalR hub, hosted job, middleware, ProblemDetails, telemetry, composition root |

In Docker, nginx serves the SPA and reverse-proxies `/api` and `/hubs` (with WebSocket upgrade) to the API, so the
browser only ever talks to one origin.

## Data model

```mermaid
erDiagram
    USERS ||--o{ PROJECT_MEMBERS : "belongs to"
    PROJECTS ||--|{ PROJECT_MEMBERS : has
    PROJECTS ||--o{ TASKS : contains
    USERS |o--o{ TASKS : "assigned to"
    TASKS ||--o{ COMMENTS : has
    USERS ||--o{ REFRESH_TOKENS : owns
    PROJECTS ||--o{ ACTIVITY_LOGS : records
    USERS ||--o{ NOTIFICATIONS : receives

    TASKS {
        int Id PK
        int ProjectId FK
        nvarchar Status "Todo | InProgress | Review | Done"
        int Position "order within column"
        date DueDate
        int AssigneeId FK "nullable"
        rowversion RowVersion "optimistic concurrency"
    }
    REFRESH_TOKENS {
        bigint Id PK
        int UserId FK
        nvarchar TokenHash UK "SHA-256, never the raw token"
        uniqueidentifier FamilyId "one per login"
        datetime2 ExpiresAtUtc
        datetime2 RevokedAtUtc "concurrency token"
        nvarchar RevokedReason
    }
    ACTIVITY_LOGS {
        bigint Id PK
        int ProjectId FK
        int ActorId FK
        nvarchar Type
        int TaskId "no FK: history outlives the task"
        nvarchar Summary
        datetime2 OccurredAtUtc
    }
    NOTIFICATIONS {
        bigint Id PK
        int UserId FK
        int TaskId FK
        nvarchar Type "DueSoon | Overdue"
        date DueDate
        datetime2 ReadAtUtc "null = unread"
    }
```

`Notifications (UserId, TaskId, Type, DueDate)` is unique, which gives the reminder job its idempotency. Deleting a
project cascades to its members, tasks, comments, activity and notifications. The full DDL is in
[`database/schema.sql`](database/schema.sql), generated from the migrations.

## API

Base path **`/api/v1`** (URL-segment versioning, [ADR 0008](docs/adr/0008-url-versioning-and-problem-details.md)).
Swagger UI is at `/swagger` in Development. All endpoints need `Authorization: Bearer <token>` except register,
login, refresh, logout and the health probes.

| Method | Route | Description | Access |
|--------|-------|-------------|--------|
| `POST` | `/auth/register` · `/auth/login` | Returns an access token and sets the refresh cookie | Anonymous, rate limited |
| `POST` | `/auth/refresh` | Rotates the refresh cookie and returns a new access token | Refresh cookie |
| `POST` | `/auth/logout` | Revokes the refresh token and clears the cookie | Refresh cookie |
| `GET` | `/auth/me` | Current user | Authenticated |
| `GET` `POST` | `/projects` | My projects / create (caller becomes Owner) | Authenticated |
| `GET` `PUT` `DELETE` | `/projects/{id}` | Details + members / update / delete | Member / Owner / Owner |
| `POST` `DELETE` | `/projects/{id}/members[/{userId}]` | Invite by email / remove | Owner |
| `GET` | `/projects/{id}/activity?page=&pageSize=` | Activity feed, newest first (`pageSize` 1–100) | Member |
| `GET` `POST` | `/projects/{projectId}/tasks` | Board tasks / create | Member |
| `GET` `PUT` `DELETE` | `/tasks/{id}` | Read / update (**`rowVersion` required**, 409 if stale) / delete | Member |
| `PATCH` | `/tasks/{id}/move` | `{ status, position }` (last writer wins) | Member |
| `GET` `POST` | `/tasks/{taskId}/comments` | List / add | Member |
| `DELETE` | `/comments/{id}` | Delete | Author or Owner |
| `GET` | `/notifications?page=&pageSize=` · `/notifications/unread-count` | My notifications | Authenticated |
| `POST` | `/notifications/{id}/read` · `/notifications/read-all` | Mark read | Authenticated |
| `GET` | `/dashboard` | Status counts, overdue, my tasks | Authenticated |
| `GET` | `/health/live` · `/health/ready` (no `/api/v1` prefix) | Liveness / readiness (DB) | Anonymous |
| WS | `/hubs/board` | SignalR: `JoinProject(id)`, `LeaveProject(id)` → `TaskCreated`, `TaskUpdated`, `TaskMoved`, `TaskDeleted`, `CommentAdded`, `NotificationCreated` | Bearer via `access_token` |

Errors are `application/problem+json` with `traceId` and `correlationId`:
`400` validation (with `errors`), `401`, `403` not owner/author, `404` missing **or not a member**, `409` duplicate or
stale `rowVersion`, `429` too many auth attempts.

## Getting started

**Prerequisites:** .NET 9 SDK · SQL Server LocalDB (or any SQL Server) · Node.js 18.19+ / 20+ / 22.

```bash
# API: http://localhost:5101  (Swagger: /swagger)
cd backend
dotnet tool restore
dotnet run --project src/TaskFlow.Api      # Development: applies migrations and seeds demo data

# SPA: http://localhost:4201
cd frontend
npm ci
npm start
```

Demo accounts (password **`Demo123!`**): `demo@taskflow.dev` (owner of *Website Redesign*), `alex@taskflow.dev`
(owner of *Mobile App Launch*), `sam@taskflow.dev`. Sign in as two of them in different browsers to see live updates.

**Docker Compose** (SQL Server + API + nginx-served SPA; SQL Server needs about 2 GB RAM for Docker):

```bash
docker compose up --build     # app http://localhost:4201 · API/Swagger http://localhost:5101/swagger
```

Startup is ordered by health checks: SQL Server accepts queries → API `/health/ready` → web. The Compose file uses
development-only credentials; override `SA_PASSWORD` and `JWT_SIGNING_KEY` via the environment or a `.env` file.

**Configuration.** `Jwt:SigningKey` has no default outside Development. Options are validated at startup, so the
app refuses to start rather than run misconfigured. Supply secrets via user-secrets or environment variables
(`Jwt__SigningKey`, `ConnectionStrings__DefaultConnection`), never source control. Other settings:
`Jwt:AccessTokenMinutes` (15), `Jwt:RefreshTokenDays` (7), `RateLimiting:Auth:PermitLimit`/`WindowSeconds` (20/60),
`Jobs:DueDateNotifications:Enabled`/`IntervalSeconds` (true/300), `Cors:AllowedOrigins`.

## Testing strategy

```
          ▲  e2e (Playwright) ··········· 2   critical journey in a real browser, two users, live updates
         ▲▲  integration (xUnit) ········ 39  real API + real SQL Server + SignalR client
       ▲▲▲▲  unit (xUnit / Karma) ········ 56 backend + 39 frontend
```

| Layer | What it proves | How to run |
|-------|----------------|------------|
| **Backend unit** (`TaskFlow.UnitTests`, 56) | Service rules on EF InMemory with a fixed `TimeProvider`: authorization, ordering, refresh rotation and reuse detection, activity entries, event publishing, reminder rules, validators | `cd backend && dotnet test tests/TaskFlow.UnitTests` |
| **Integration** (`TaskFlow.IntegrationTests`, 39) | The real HTTP pipeline on real SQL Server: cookies and rotation, 401/403/404 matrix, ProblemDetails shape, versioned routes, security headers, health probes, rowversion 409, paging validation, unique-index idempotency, SignalR auth and group isolation | `cd backend && dotnet test tests/TaskFlow.IntegrationTests` |
| **Frontend unit** (Karma/Jasmine, 39) | Auth service (shared refresh, session restore), interceptor (refresh-once, queued 401s, no loops), guards, realtime service (events, resync), bell, task dialog 409 handling | `cd frontend && npm test -- --watch=false --browsers=ChromeHeadless` |
| **E2E** (Playwright, 2) | Two signed-in users: create → teammate's board updates live → move → activity feed → delete; session survives reload; sign out | see below |

**Integration test database.** The tests use LocalDB by default. Set `TEST_SQL_CONNECTION` to use another server
(CI uses a SQL Server 2022 service container), for example
`TEST_SQL_CONNECTION="Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True"`. Each run creates
`TaskFlow_IT_<guid>`, migrates it and drops it afterwards.

**E2E prerequisites.** The e2e tests need the API running in Development (seeded database) on :5101 and the SPA on :4201
(`npm start`). They use the locally installed Chrome (`channel: 'chrome'`); set `E2E_BASE_URL` to target another URL.
```bash
cd frontend && npm run e2e
```
The e2e tests are not part of CI yet (see [What I'd do next](#what-id-do-next-for-production)).

**Static checks.** The .NET build treats warnings as errors with `latest-recommended` analyzers. `npm run lint` runs ESLint
with angular-eslint (TS and template rules, including accessibility).

## Observability

- **Logs**: Serilog. Human-readable in Development, compact JSON otherwise. Every event carries `CorrelationId`, the
  request-completion log carries `UserId`, `ClientIp` and `Endpoint`, and health probes are logged at Verbose to keep noise down.
- **Correlation**: `X-Correlation-ID` is accepted if well-formed (≤ 64 chars of `[A-Za-z0-9-_.]`), otherwise generated,
  echoed on the response, added to the log context and the current trace span, and included in ProblemDetails.
- **Tracing & metrics**: OpenTelemetry traces (ASP.NET Core, HttpClient, EF Core) and metrics (ASP.NET Core, HttpClient, runtime), plus custom metrics
  `taskflow.auth.refresh_token_reuse` and `taskflow.notifications.created`. Traces and metrics are exported (logs stay in Serilog) only when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set (for example the .NET Aspire dashboard or an OpenTelemetry Collector), so there's no cost otherwise.
- **Health**: `/health/live` (process up, no dependencies) and `/health/ready` (database reachable) are JSON reports,
  wired into the Docker health checks.

## Security

- Access token: 15-minute JWT (HMAC-SHA256), memory-only in the SPA. Refresh token: HttpOnly, `Secure`,
  `SameSite=Strict`, scoped to `/api/v1/auth`, hashed at rest, rotated, with reuse detection that revokes the family.
- BCrypt password hashes. Login doesn't reveal whether the email or the password was wrong.
- Per-IP fixed-window rate limiting on register, login and refresh.
- Authorization in one guard (`ProjectAccessGuard`), reused by the SignalR hub. Non-members can't confirm a project exists.
- Security headers on the API (`nosniff`, `DENY`, `no-referrer`, COOP/CORP, a locked-down CSP except for Swagger) and on
  the nginx-served SPA (`script-src 'self'`; critical-CSS inlining is disabled so no inline handler is needed). HSTS outside Development.
- Options (`Jwt`, rate limits, jobs) are validated with `ValidateOnStart`. Secrets come from configuration, never the repo.
- Containers run as non-root. CodeQL and Dependabot run in CI.
- Known gap: Compose enables `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, which trusts forwarded headers from any proxy. This
  is fine for the local stack. A real deployment must restrict `KnownProxies`/`KnownNetworks` to the ingress, otherwise
  clients can spoof their IP and evade the rate limit.

## Design decisions & trade-offs

Full reasoning is in the [ADRs](docs/adr/README.md). The trade-offs I accepted deliberately:

| Decision | Trade-off accepted |
|----------|--------------------|
| Services use EF Core directly (no repositories) | Application references EF Core. Less code, and the abstraction we'd add has no second implementation. |
| Activity entry in the same `SaveChanges` as the change | Consistent by construction, with no outbox. Task *creation* needs a second save (the id is generated), leaving a tiny window. |
| Board events published after commit, fire-and-forget | A crash between commit and publish loses one live event. Clients refetch on reconnect and on the next interaction. |
| Moves are last-writer-wins, edits are optimistic-concurrency checked | Moves converge via realtime refetch. A dialog opened before a teammate's move may get a (safe) 409 because sibling row versions change. |
| Offset pagination | Simple, and fine for feeds of this size. Keyset on `(OccurredAtUtc, Id)` is the upgrade path. The board itself isn't paginated. |
| Refresh-token reuse detection | Two tabs refreshing in the same instant can trip it and sign the user out (rare with 15-minute tokens). |
| Reminder job in-process | Every instance runs it. That is correct thanks to the unique index, but redundant when scaled out. Due dates are evaluated in UTC calendar days. |
| Integration tests on LocalDB / service container instead of Testcontainers | No Docker needed on dev machines. The suite runs sequentially (about 15 s locally). |
| `Status` stored as a string | Readable for reporting, but `ORDER BY Status` is alphabetical. The UI groups by status, so this is harmless. |
| FluentAssertions pinned to 6.x | Version 7+ is commercially licensed. Dependabot ignores the major. |
| OpenTelemetry EF Core instrumentation is a beta package | It's the only EF instrumentation available; isolated to telemetry, easy to remove. |

## What I'd do next for production

Ordered by risk reduction:

1. **Scale-out readiness**: a SignalR backplane (Redis or Azure SignalR Service), a distributed lock or a dedicated worker for the
   reminder job, and Data Protection keys persisted outside the container (the API currently logs that keys are ephemeral).
2. **Forwarded headers locked to the ingress** (`KnownNetworks`), and a deliberate readiness timeout (`/health/ready` waits for
   the SQL connect timeout when the DB is unreachable).
3. **Refresh-token hygiene**: a cleanup job for expired/revoked rows, an absolute family lifetime, and a cross-tab refresh
   lock (`BroadcastChannel` / Web Locks API).
4. **Run the Playwright journey in CI** against the Compose stack, with traces uploaded on failure.
5. **Evict removed members from SignalR groups** immediately (track connections per user).
6. **Transactional outbox** if anything outside the app ever needs the board or activity events.
7. **Per-user time zones** for due-date reminders, and e-mail or web-push delivery.
8. **Deployment**: image publishing and signing, an environment promotion workflow, and migrations as a separate step (a bundle
   or idempotent script) rather than on startup. Today only Development migrates automatically.
9. **Coverage gates and mutation testing** once the baseline is agreed. CI already collects Cobertura coverage but
   doesn't enforce a threshold.

## Project structure

```
TaskFlow/
├── .github/                    # CI, CodeQL, Dependabot
├── backend/
│   ├── Directory.Build.props   # warnings-as-errors, analyzers, shared settings
│   ├── Directory.Packages.props# central package versions
│   ├── Dockerfile              # multi-stage, non-root, HEALTHCHECK
│   ├── src/
│   │   ├── TaskFlow.Domain/            # entities, enums
│   │   ├── TaskFlow.Application/       # Features/{Auth,Projects,Tasks,Comments,Activity,Notifications,Realtime,Dashboard}
│   │   │                               # Common/{Security,Paging,Diagnostics,Exceptions,Interfaces}
│   │   ├── TaskFlow.Infrastructure/    # Persistence (DbContext, configurations, migrations, seed), Identity
│   │   └── TaskFlow.Api/               # Controllers, Realtime (hub + publishers), BackgroundJobs,
│   │                                   # Middleware, ErrorHandling, Extensions (logging, telemetry, health)
│   └── tests/
│       ├── TaskFlow.UnitTests/
│       └── TaskFlow.IntegrationTests/  # WebApplicationFactory + SQL Server + Respawn
├── frontend/
│   ├── Dockerfile · nginx/     # build → nginx-unprivileged, SPA fallback, /api + /hubs proxy
│   ├── e2e/                    # Playwright
│   └── src/app/
│       ├── core/               # auth (in-memory session, interceptor, guards), realtime, services, models
│       ├── layout/             # shell, notification bell
│       ├── shared/
│       └── features/           # auth, dashboard, projects, board (+ activity panel, task dialog)
├── database/                   # generated schema.sql, reporting objects
├── docs/adr/                   # architecture decision records
└── docker-compose.yml
```

## License

[MIT](LICENSE) © Hussein Afaneh
