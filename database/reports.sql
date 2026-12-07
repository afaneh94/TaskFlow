/* =============================================================================
   TaskFlow - reporting objects
   -----------------------------------------------------------------------------
   Hand-written views and stored procedures on top of the EF Core schema.
   Safe to re-run (CREATE OR ALTER). Requires SQL Server 2016 SP1 or later.

   Apply:   sqlcmd -S "(localdb)\MSSQLLocalDB" -d TaskFlowDb -i reports.sql
   ========================================================================== */
SET NOCOUNT ON;
GO

/* -----------------------------------------------------------------------------
   View: dbo.vw_ProjectProgress
   One row per project with task counts per Kanban column, overdue count and a
   completion percentage. "Overdue" is evaluated against the current UTC date.
----------------------------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.vw_ProjectProgress
AS
SELECT
    p.Id                                                        AS ProjectId,
    p.Name                                                      AS ProjectName,
    p.CreatedAtUtc,
    (SELECT COUNT(*) FROM dbo.ProjectMembers pm WHERE pm.ProjectId = p.Id) AS MemberCount,
    COUNT(t.Id)                                                 AS TotalTasks,
    SUM(CASE WHEN t.Status = 'Todo'       THEN 1 ELSE 0 END)    AS TodoTasks,
    SUM(CASE WHEN t.Status = 'InProgress' THEN 1 ELSE 0 END)    AS InProgressTasks,
    SUM(CASE WHEN t.Status = 'Review'     THEN 1 ELSE 0 END)    AS ReviewTasks,
    SUM(CASE WHEN t.Status = 'Done'       THEN 1 ELSE 0 END)    AS DoneTasks,
    SUM(CASE WHEN t.Status <> 'Done'
              AND t.DueDate < CAST(SYSUTCDATETIME() AS date) THEN 1 ELSE 0 END) AS OverdueTasks,
    CAST(CASE WHEN COUNT(t.Id) = 0 THEN 0
              ELSE 100.0 * SUM(CASE WHEN t.Status = 'Done' THEN 1 ELSE 0 END) / COUNT(t.Id)
         END AS DECIMAL(5, 2))                                  AS CompletionPercent
FROM dbo.Projects p
LEFT JOIN dbo.Tasks t ON t.ProjectId = p.Id
GROUP BY p.Id, p.Name, p.CreatedAtUtc;
GO

/* -----------------------------------------------------------------------------
   View: dbo.vw_OverdueTasks
   Open tasks whose due date has passed, with project and assignee details.
----------------------------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.vw_OverdueTasks
AS
SELECT
    t.Id                                                        AS TaskId,
    t.Title,
    t.Status,
    t.Priority,
    t.DueDate,
    DATEDIFF(DAY, t.DueDate, CAST(SYSUTCDATETIME() AS date))    AS DaysOverdue,
    p.Id                                                        AS ProjectId,
    p.Name                                                      AS ProjectName,
    u.Id                                                        AS AssigneeId,
    u.DisplayName                                               AS AssigneeName
FROM dbo.Tasks t
INNER JOIN dbo.Projects p ON p.Id = t.ProjectId
LEFT JOIN dbo.Users u     ON u.Id = t.AssigneeId
WHERE t.Status <> 'Done'
  AND t.DueDate < CAST(SYSUTCDATETIME() AS date);
GO

/* -----------------------------------------------------------------------------
   Procedure: dbo.usp_GetProjectProgressSummary
   Returns two result sets for a project (or all projects when @ProjectId is NULL):
     1. Progress summary per project (same shape as vw_ProjectProgress, but
        overdue is evaluated as of @AsOfDate so historical reports are possible).
     2. Workload per member: open tasks, high/critical open tasks, overdue tasks
        and tasks completed.
   Optional @UserId restricts the output to projects that user belongs to,
   mirroring the API's visibility rules.
----------------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.usp_GetProjectProgressSummary
    @ProjectId INT  = NULL,
    @UserId    INT  = NULL,
    @AsOfDate  DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @AsOfDate = COALESCE(@AsOfDate, CAST(SYSUTCDATETIME() AS date));

    DECLARE @Projects TABLE (ProjectId INT PRIMARY KEY);

    INSERT INTO @Projects (ProjectId)
    SELECT p.Id
    FROM dbo.Projects p
    WHERE (@ProjectId IS NULL OR p.Id = @ProjectId)
      AND (@UserId IS NULL OR EXISTS (
              SELECT 1 FROM dbo.ProjectMembers pm
              WHERE pm.ProjectId = p.Id AND pm.UserId = @UserId));

    /* 1. Project progress */
    SELECT
        p.Id                                                    AS ProjectId,
        p.Name                                                  AS ProjectName,
        owner.DisplayName                                       AS OwnerName,
        COUNT(t.Id)                                             AS TotalTasks,
        SUM(CASE WHEN t.Status = 'Todo'       THEN 1 ELSE 0 END) AS TodoTasks,
        SUM(CASE WHEN t.Status = 'InProgress' THEN 1 ELSE 0 END) AS InProgressTasks,
        SUM(CASE WHEN t.Status = 'Review'     THEN 1 ELSE 0 END) AS ReviewTasks,
        SUM(CASE WHEN t.Status = 'Done'       THEN 1 ELSE 0 END) AS DoneTasks,
        SUM(CASE WHEN t.Status <> 'Done' AND t.DueDate < @AsOfDate THEN 1 ELSE 0 END) AS OverdueTasks,
        SUM(CASE WHEN t.AssigneeId IS NULL AND t.Status <> 'Done' THEN 1 ELSE 0 END)  AS UnassignedOpenTasks,
        CAST(CASE WHEN COUNT(t.Id) = 0 THEN 0
                  ELSE 100.0 * SUM(CASE WHEN t.Status = 'Done' THEN 1 ELSE 0 END) / COUNT(t.Id)
             END AS DECIMAL(5, 2))                              AS CompletionPercent,
        MIN(CASE WHEN t.Status <> 'Done' THEN t.DueDate END)    AS NextDueDate
    FROM @Projects sel
    INNER JOIN dbo.Projects p        ON p.Id = sel.ProjectId
    LEFT JOIN dbo.ProjectMembers om  ON om.ProjectId = p.Id AND om.Role = 'Owner'
    LEFT JOIN dbo.Users owner        ON owner.Id = om.UserId
    LEFT JOIN dbo.Tasks t            ON t.ProjectId = p.Id
    GROUP BY p.Id, p.Name, owner.DisplayName
    ORDER BY p.Name;

    /* 2. Member workload */
    SELECT
        pm.ProjectId,
        u.Id                                                    AS UserId,
        u.DisplayName,
        pm.Role,
        SUM(CASE WHEN t.Id IS NOT NULL AND t.Status <> 'Done' THEN 1 ELSE 0 END) AS OpenTasks,
        SUM(CASE WHEN t.Status <> 'Done' AND t.Priority IN ('High', 'Critical') THEN 1 ELSE 0 END) AS HighPriorityOpenTasks,
        SUM(CASE WHEN t.Status <> 'Done' AND t.DueDate < @AsOfDate THEN 1 ELSE 0 END) AS OverdueTasks,
        SUM(CASE WHEN t.Status = 'Done' THEN 1 ELSE 0 END)      AS CompletedTasks
    FROM @Projects sel
    INNER JOIN dbo.ProjectMembers pm ON pm.ProjectId = sel.ProjectId
    INNER JOIN dbo.Users u           ON u.Id = pm.UserId
    LEFT JOIN dbo.Tasks t            ON t.ProjectId = pm.ProjectId AND t.AssigneeId = pm.UserId
    GROUP BY pm.ProjectId, u.Id, u.DisplayName, pm.Role
    ORDER BY pm.ProjectId, OpenTasks DESC, u.DisplayName;
END;
GO

/* Example usage:
   SELECT * FROM dbo.vw_ProjectProgress ORDER BY CompletionPercent DESC;
   SELECT * FROM dbo.vw_OverdueTasks ORDER BY DaysOverdue DESC;
   EXEC dbo.usp_GetProjectProgressSummary;                       -- all projects
   EXEC dbo.usp_GetProjectProgressSummary @ProjectId = 1;
   EXEC dbo.usp_GetProjectProgressSummary @UserId = 1, @AsOfDate = '2025-01-31';
*/
