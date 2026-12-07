# 0001. Clean Architecture with one project-access guard in the Application layer

- Status: Accepted

## Context

TaskFlow is a multi-user API where almost every request is scoped to a project, and the most damaging bug class is
an authorization gap (user A reading or changing user B's project). The codebase is small, but it will grow by
features (tasks, comments, activity, notifications, realtime), each of which needs the same membership rules.

## Decision

- Four projects with inward-only dependencies: `Domain` (entities, enums, no dependencies) ← `Application`
  (use-case services, DTOs, validators, interfaces such as `IApplicationDbContext`, `IBoardEventPublisher`) ←
  `Infrastructure` (EF Core, JWT, password hashing) and `Api` (controllers, middleware, SignalR, hosted jobs).
- Application services use `IApplicationDbContext` (EF Core `DbSet`s) directly instead of a repository layer. EF
  Core already is a unit of work + repository; wrapping it again would add code without adding a seam we use.
- Project authorization lives in one place, `ProjectAccessGuard`: `RequireMemberAsync` / `RequireOwnerAsync`.
  Every service method that touches project data calls it first, and the SignalR hub reuses the same membership
  query before adding a connection to a project group. Non-members get **404** (existence isn't leaked), members
  without the right role get **403**.
- Controllers are thin: bind, call one service method, map the result. Exceptions (`NotFoundException`,
  `ForbiddenException`, `ConflictException`, `ValidationException`) are translated to ProblemDetails centrally (ADR 0008).

## Consequences

- Authorization is testable without HTTP (unit tests run services on EF InMemory) *and* end to end
  (`AuthorizationTests` in the integration suite check 404/403 over HTTP for outsiders and non-owners).
- Application references `Microsoft.EntityFrameworkCore` for `DbSet`/`ToListAsync`. That is a deliberate leak of
  the ORM into the use-case layer, accepted in exchange for not maintaining repositories.
- The guard is a convention, not enforced by the type system: a new service method can forget to call it. The
  integration tests for each endpoint family are the backstop.

## Alternatives considered

- **ASP.NET Core resource-based authorization handlers** (`IAuthorizationService` + requirements): idiomatic, but
  splits the rule between attributes and handlers, and services called from the hub or the background job would
  still need their own checks.
- **Generic repositories / specification pattern**: more abstraction than this domain needs.
- **MediatR / CQRS handlers**: adds a dependency and indirection; plain services are easier to follow at this size.
