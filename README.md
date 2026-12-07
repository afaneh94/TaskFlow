# TaskFlow

**Team project & task management with Kanban boards** — a full-stack demo built with **ASP.NET Core 9**, **Angular 19** and **SQL Server**.

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-13-239120?logo=csharp&logoColor=white)
![EF Core](https://img.shields.io/badge/EF%20Core-9-512BD4)
![SQL Server](https://img.shields.io/badge/SQL%20Server-2022-CC2927?logo=microsoftsqlserver&logoColor=white)
![Angular](https://img.shields.io/badge/Angular-19-DD0031?logo=angular&logoColor=white)
![Angular Material](https://img.shields.io/badge/Material-19-757575?logo=materialdesign&logoColor=white)
![xUnit](https://img.shields.io/badge/tests-xUnit-5E1F87)
![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)

Teams create projects, invite members, and move tasks across a drag-and-drop board (**To do → In progress → Review → Done**). Each task has a priority, due date, assignee and comment thread. A dashboard summarises work across all of your projects.

---

## Contents

- [Features](#features)
- [Tech stack](#tech-stack)
- [Architecture](#architecture)
- [Data model](#data-model)
- [API endpoints](#api-endpoints)
- [Getting started](#getting-started)
- [Demo credentials](#demo-credentials)
- [Project structure](#project-structure)
- [Design notes](#design-notes)
- [Testing](#testing)

## Features

**Authentication**
- Register and sign in with email and password (BCrypt hashes, JWT access tokens).
- Angular HTTP interceptor adds the bearer token; route guards protect pages and send expired sessions back to sign-in.
- Rate limiting on the anonymous auth endpoints.

**Projects and membership**
- Create, rename and delete projects. The creator becomes the **Owner**.
- Owners add registered users by email as **Members** and can remove them. Removed members' tasks are unassigned.
- Access is enforced in the API: non-members get **404** (the project's existence isn't revealed) and members trying owner-only actions get **403**.

**Tasks and Kanban board**
- Tasks have a title, description, status, priority (Low/Medium/High/Critical), due date, assignee (must be a project member) and a position within the column.
- Drag-and-drop between and within columns (Angular CDK). The UI updates straight away, the change is saved through `PATCH /api/tasks/{id}/move`, and the server renumbers both columns.
- Overdue tasks are highlighted.

**Comments**
- Threaded per task. Authors can delete their own comments; project owners can delete any comment.

**Dashboard**
- Number of projects, open and overdue tasks, completion rate, counts by status, your open assignments, and overdue tasks across your projects.

**Platform**
- Errors are returned as RFC 9457 **ProblemDetails** (validation errors as `ValidationProblemDetails`).
- Swagger UI with JWT "Authorize" support.
- SQL reporting view and stored procedure in [`database/`](database/README.md).
- Development seed data, Docker Compose stack, and unit tests.

## Tech stack

| Layer | Technology |
|-------|------------|
| API | ASP.NET Core 9 (controllers), JWT Bearer auth, Swashbuckle/OpenAPI, built-in rate limiter |
| Application | FluentValidation, service layer with DTOs (records), `TimeProvider` for testable time |
| Persistence | EF Core 9, SQL Server / LocalDB, migrations, `IEntityTypeConfiguration<T>` |
| Security | BCrypt.Net-Next password hashing, HMAC-SHA256 signed JWTs |
| Frontend | Angular 19 standalone components, signals, reactive forms, Angular Material 19, CDK drag-drop |
| Tests | xUnit, FluentAssertions, EF Core InMemory |
| Tooling | Docker Compose (SQL Server 2022 + API), EditorConfig |

## Architecture

The backend follows **Clean Architecture**: dependencies point inward, and the domain has no framework dependencies.

```mermaid
flowchart LR
    subgraph Client["Angular 19 SPA :4201"]
        UI[Standalone components<br/>Material + CDK]
        SVC[Typed HTTP services]
        INT[Auth interceptor<br/>+ route guards]
        UI --> SVC --> INT
    end

    subgraph Api["TaskFlow.Api :5101"]
        MW[Exception middleware<br/>ProblemDetails]
        CTRL[Controllers]
        AUTH[JWT Bearer / CORS / Rate limit]
    end

    subgraph App["TaskFlow.Application"]
        SERV[Services<br/>Auth / Projects / Tasks / Comments / Dashboard]
        VAL[FluentValidation]
        GUARD[ProjectAccessGuard]
        IFACE[[Interfaces<br/>IApplicationDbContext, IJwtTokenGenerator, IPasswordHasher]]
    end

    subgraph Infra["TaskFlow.Infrastructure"]
        DB[AppDbContext<br/>EF Core 9]
        JWT[JwtTokenGenerator]
        HASH[BCryptPasswordHasher]
        SEED[DbSeeder]
    end

    DOM[(TaskFlow.Domain<br/>Entities & enums)]
    SQL[(SQL Server)]

    INT -- "REST + Bearer JWT" --> MW --> AUTH --> CTRL --> SERV
    SERV --> VAL
    SERV --> GUARD
    SERV --> IFACE
    Infra -. implements .-> IFACE
    DB --> SQL
    App --> DOM
    Infra --> DOM
```

| Project | Responsibility | References |
|---------|----------------|------------|
| `TaskFlow.Domain` | Entities (`User`, `Project`, `ProjectMember`, `TaskItem`, `Comment`) and enums | — |
| `TaskFlow.Application` | Use cases (services), DTOs, validators, authorization guard, abstractions | Domain |
| `TaskFlow.Infrastructure` | EF Core DbContext, entity configurations, migrations, JWT, BCrypt, seeding | Application |
| `TaskFlow.Api` | HTTP: controllers, middleware, auth, Swagger, CORS, composition root | Infrastructure |
| `TaskFlow.UnitTests` | Service and validator tests | Infrastructure |

## Data model

```mermaid
erDiagram
    USERS ||--o{ PROJECT_MEMBERS : "belongs to"
    PROJECTS ||--|{ PROJECT_MEMBERS : "has"
    PROJECTS ||--o{ TASKS : "contains"
    USERS |o--o{ TASKS : "assigned to"
    USERS ||--o{ TASKS : "created"
    TASKS ||--o{ COMMENTS : "has"
    USERS ||--o{ COMMENTS : "writes"

    USERS {
        int Id PK
        nvarchar Email UK
        nvarchar DisplayName
        nvarchar PasswordHash
        datetime2 CreatedAtUtc
    }
    PROJECTS {
        int Id PK
        nvarchar Name
        nvarchar Description
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
    PROJECT_MEMBERS {
        int ProjectId PK, FK
        int UserId PK, FK
        nvarchar Role "Owner | Member"
        datetime2 JoinedAtUtc
    }
    TASKS {
        int Id PK
        int ProjectId FK
        nvarchar Title
        nvarchar Description
        nvarchar Status "Todo | InProgress | Review | Done"
        nvarchar Priority "Low | Medium | High | Critical"
        date DueDate
        int Position "order within column"
        int AssigneeId FK "nullable"
        int CreatedById FK
        datetime2 CreatedAtUtc
        datetime2 UpdatedAtUtc
    }
    COMMENTS {
        int Id PK
        int TaskItemId FK
        int AuthorId FK
        nvarchar Body
        datetime2 CreatedAtUtc
    }
```

Deleting a project cascades to its members, tasks and comments. Foreign keys to `Users` use `RESTRICT`, which avoids SQL Server's multiple-cascade-path errors; users are never hard-deleted. The board query is backed by a composite index on `(ProjectId, Status, Position)`.

## API endpoints

Base URL: `http://localhost:5101`. Every endpoint except register, login and `/health` needs `Authorization: Bearer <token>`.

| Method | Route | Description | Access |
|--------|-------|-------------|--------|
| `POST` | `/api/auth/register` | Create an account, returns token | Anonymous |
| `POST` | `/api/auth/login` | Sign in, returns token | Anonymous |
| `GET` | `/api/auth/me` | Current user | Authenticated |
| `GET` | `/api/projects` | Projects I belong to (with counts) | Authenticated |
| `POST` | `/api/projects` | Create project (caller becomes Owner) | Authenticated |
| `GET` | `/api/projects/{id}` | Project details + members | Member |
| `PUT` | `/api/projects/{id}` | Update name/description | Owner |
| `DELETE` | `/api/projects/{id}` | Delete project (cascades) | Owner |
| `POST` | `/api/projects/{id}/members` | Invite registered user by email `{ email }` | Owner |
| `DELETE` | `/api/projects/{id}/members/{userId}` | Remove member (unassigns their tasks) | Owner |
| `GET` | `/api/projects/{projectId}/tasks` | All tasks of the board, ordered | Member |
| `POST` | `/api/projects/{projectId}/tasks` | Create task (appended to its column) | Member |
| `GET` | `/api/tasks/{id}` | Task details | Member |
| `PUT` | `/api/tasks/{id}` | Update task (status change appends to new column) | Member |
| `PATCH` | `/api/tasks/{id}/move` | Move/reorder `{ status, position }` | Member |
| `DELETE` | `/api/tasks/{id}` | Delete task | Member |
| `GET` | `/api/tasks/{taskId}/comments` | List comments | Member |
| `POST` | `/api/tasks/{taskId}/comments` | Add comment `{ body }` | Member |
| `DELETE` | `/api/comments/{id}` | Delete comment | Author or Owner |
| `GET` | `/api/dashboard` | Status counts, overdue tasks, my tasks | Authenticated |
| `GET` | `/health` | Liveness probe | Anonymous |

Error status codes: `400` validation (`ValidationProblemDetails`), `401` unauthenticated or bad credentials, `403` member lacks the owner role, `404` resource missing **or** the caller isn't a member, `409` conflict (duplicate email or member), `429` too many auth attempts.

<details>
<summary>Example: move a task</summary>

```http
PATCH /api/tasks/16/move
Authorization: Bearer eyJhbGciOi...
Content-Type: application/json

{ "status": "InProgress", "position": 0 }
```

```json
{ "id": 16, "projectId": 3, "title": "Task D", "status": "InProgress", "position": 0,
  "priority": "Medium", "dueDate": "2099-01-01", "assigneeId": null, "isOverdue": false, "...": "..." }
```
</details>

## Getting started

### Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download)
- SQL Server **LocalDB** (installed with Visual Studio), or any SQL Server instance, or Docker
- [Node.js](https://nodejs.org/) 18.19+ or 20+, and npm

### 1. Run the API

```bash
cd backend
dotnet tool restore                      # installs the local dotnet-ef tool
dotnet ef database update -p src/TaskFlow.Infrastructure -s src/TaskFlow.Api   # optional: the API also migrates on startup in Development
dotnet run --project src/TaskFlow.Api
```

- API: <http://localhost:5101>. Swagger UI: <http://localhost:5101/swagger>
- In **Development** the API applies pending migrations and seeds demo data into an empty database.
- Default connection string (`appsettings.json`):
  `Server=(localdb)\MSSQLLocalDB;Database=TaskFlowDb;Trusted_Connection=True;TrustServerCertificate=True`

### 2. Run the frontend

```bash
cd frontend
npm install
npm start            # ng serve on http://localhost:4201
```

Open <http://localhost:4201> and sign in with the demo account.

### 3. (Optional) Install the reporting objects

```bash
sqlcmd -S "(localdb)\MSSQLLocalDB" -d TaskFlowDb -i database/reports.sql
```

### Alternative: Docker Compose

```bash
docker compose up --build     # SQL Server 2022 + API on http://localhost:5101
```

Then run the frontend as in step 2. The Compose file uses development-only credentials. Override `SA_PASSWORD` and `JWT_SIGNING_KEY` through environment variables or a `.env` file.

### Configuration and secrets

`appsettings.Development.json` contains a **placeholder JWT signing key for local development only**. The base `appsettings.json` leaves the key empty, and the app won't start without one. Outside development, supply secrets through **user-secrets** or **environment variables**, never source control:

```bash
# local machine
dotnet user-secrets init --project src/TaskFlow.Api
dotnet user-secrets set "Jwt:SigningKey" "<random 64+ char string>" --project src/TaskFlow.Api

# containers / CI
export Jwt__SigningKey="<random 64+ char string>"
export ConnectionStrings__DefaultConnection="Server=...;Database=TaskFlowDb;..."
```

## Demo credentials

All seeded accounts use the password **`Demo123!`**:

| Email | Name | Notes |
|-------|------|-------|
| `demo@taskflow.dev` | Demo User | Owner of *Website Redesign*, member of *Mobile App Launch* |
| `alex@taskflow.dev` | Alex Morgan | Owner of *Mobile App Launch* |
| `sam@taskflow.dev` | Sam Rivera | Member of *Website Redesign* |

The seed data is fictional. Due dates are relative to the seed date, so some tasks show as overdue.

## Project structure

```
TaskFlow/
├── backend/
│   ├── TaskFlow.sln
│   ├── Dockerfile
│   ├── .config/dotnet-tools.json         # local dotnet-ef tool
│   ├── src/
│   │   ├── TaskFlow.Domain/
│   │   │   ├── Common/                   # AuditableEntity
│   │   │   ├── Entities/                 # User, Project, ProjectMember, TaskItem, Comment
│   │   │   └── Enums/                    # TaskItemStatus, TaskPriority, ProjectRole
│   │   ├── TaskFlow.Application/
│   │   │   ├── Common/                   # exceptions, interfaces, ProjectAccessGuard
│   │   │   ├── Features/
│   │   │   │   ├── Auth/                 # DTOs, validators, AuthService
│   │   │   │   ├── Projects/
│   │   │   │   ├── Tasks/
│   │   │   │   ├── Comments/
│   │   │   │   └── Dashboard/
│   │   │   └── DependencyInjection.cs
│   │   ├── TaskFlow.Infrastructure/
│   │   │   ├── Identity/                 # JwtTokenGenerator, BCryptPasswordHasher, JwtOptions
│   │   │   ├── Persistence/
│   │   │   │   ├── Configurations/       # IEntityTypeConfiguration<T> per entity
│   │   │   │   ├── Migrations/
│   │   │   │   ├── Seed/DbSeeder.cs
│   │   │   │   └── AppDbContext.cs
│   │   │   └── DependencyInjection.cs
│   │   └── TaskFlow.Api/
│   │       ├── Controllers/
│   │       ├── Extensions/               # auth, Swagger, CORS registration
│   │       ├── Middleware/               # ExceptionHandlingMiddleware -> ProblemDetails
│   │       ├── Services/                 # CurrentUserService
│   │       └── Program.cs
│   └── tests/TaskFlow.UnitTests/
│       ├── Common/TestFixture.cs
│       ├── Services/
│       └── Validators/
├── frontend/
│   └── src/
│       ├── environments/
│       └── app/
│           ├── core/                     # auth (service, interceptor, guards), models, API services
│           ├── layout/                   # app shell (toolbar + outlet)
│           ├── shared/                   # confirm dialog, task metadata helpers
│           └── features/
│               ├── auth/                 # login, register
│               ├── dashboard/
│               ├── projects/             # list + create/edit dialog
│               └── board/                # Kanban board, task card, task dialog, members dialog
├── database/
│   ├── schema.sql                        # generated, idempotent
│   ├── reports.sql                       # views + stored procedure
│   └── README.md
├── docker-compose.yml
├── .editorconfig
├── .gitignore
└── LICENSE
```

## Design notes

- **Authorization lives in the application layer.** `ProjectAccessGuard` is the only place that decides membership and ownership, so controllers stay thin and the rules are unit-tested. Non-members get `404` rather than `403`, so project IDs can't be probed.
- **Ordering.** Every column keeps contiguous `0..n-1` positions. A move removes the task from its source column, inserts it at the clamped target index, and renumbers both columns in one `SaveChanges`. The UI applies the same change optimistically and reloads if the API rejects it.
- **Validation in two layers.** FluentValidation handles request shape. Rules that need data (for example, "assignee must be a project member") run in the service and raise the same `ValidationException`, so clients always get one error format.
- **Projection over loading.** Read endpoints project straight into DTOs. For example, the comment count is a SQL `COUNT`, not a loaded collection.
- **Testable time.** Services use .NET's `TimeProvider`, so "overdue" logic is tested with a fixed clock.
- **Enums stored as strings** keep the database readable for reporting (`database/reports.sql`).
- **Known simplifications:** invitations add existing accounts directly (no email delivery or acceptance step), there are no refresh tokens (access tokens last 2 hours), and boards aren't paginated.

## Testing

```bash
cd backend
dotnet test
```

The suite has **30 test cases (26 test methods)**, using xUnit, FluentAssertions and the EF Core InMemory provider:

- **AuthService**: email normalisation, hashing, duplicate email, bad credentials.
- **ProjectService**: owner on create, visibility, `404` for non-members, `403` for non-owners, invites, removing members.
- **TaskService**: append on create, assignee-membership rule, moves across and within columns, clamping, closing gaps on delete, overdue flag, non-member access.
- **CommentService / DashboardService**: delete permissions, aggregation limited to the user's projects.
- **Validators**: password policy, task, move and project rules.

## License

[MIT](LICENSE) © Hussein Afaneh
