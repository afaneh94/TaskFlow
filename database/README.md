# Database

SQL Server scripts for TaskFlow. The schema is owned by **EF Core migrations** (`backend/src/TaskFlow.Infrastructure/Persistence/Migrations`); the files here are for DBAs, CI pipelines and reporting.

| File | Purpose |
|------|---------|
| `schema.sql` | Idempotent DDL generated from the migrations (`dotnet ef migrations script --idempotent`). Safe to run on an empty or already-migrated database. |
| `reports.sql` | Hand-written reporting objects (re-runnable, `CREATE OR ALTER`). |

## Reporting objects

| Object | Type | Description |
|--------|------|-------------|
| `dbo.vw_ProjectProgress` | View | One row per project: task counts per Kanban column, overdue count, completion %. |
| `dbo.vw_OverdueTasks` | View | Open tasks past their due date, with project, assignee and days overdue. |
| `dbo.usp_GetProjectProgressSummary` | Stored procedure | `@ProjectId`, `@UserId`, `@AsOfDate` (all optional). Returns (1) a progress summary per project and (2) member workload: open, high-priority, overdue and completed tasks. `@UserId` limits results to that user's projects, mirroring API visibility rules. |

Enum columns (`Status`, `Priority`, `Role`) are stored as strings (e.g. `'InProgress'`), so the reports read naturally.

## Usage

```powershell
# Regenerate the schema script after adding a migration (run from backend/)
dotnet ef migrations script --idempotent -p src/TaskFlow.Infrastructure -s src/TaskFlow.Api -o ../database/schema.sql

# Install the reporting objects (run after the API has created the database)
sqlcmd -S "(localdb)\MSSQLLocalDB" -d TaskFlowDb -i database/reports.sql
```

```sql
SELECT * FROM dbo.vw_ProjectProgress ORDER BY CompletionPercent DESC;
SELECT * FROM dbo.vw_OverdueTasks ORDER BY DaysOverdue DESC;
EXEC dbo.usp_GetProjectProgressSummary @UserId = 1;
```
