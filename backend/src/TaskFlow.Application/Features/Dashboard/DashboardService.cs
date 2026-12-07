using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Dashboard;

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(CancellationToken ct = default);
}

/// <summary>Aggregates across every project the current user belongs to.</summary>
public sealed class DashboardService(IApplicationDbContext db, ICurrentUserService currentUser, TimeProvider clock)
    : IDashboardService
{
    private const int ListLimit = 10;

    public async Task<DashboardDto> GetAsync(CancellationToken ct = default)
    {
        var userId = currentUser.UserId;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        var projectIds = db.ProjectMembers.Where(m => m.UserId == userId).Select(m => m.ProjectId);
        var visibleTasks = db.Tasks.AsNoTracking().Where(t => projectIds.Contains(t.ProjectId));

        var projectCount = await projectIds.CountAsync(ct);

        var grouped = await visibleTasks
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        // Always return all four statuses so the client can render a stable chart.
        var statusCounts = Enum.GetValues<TaskItemStatus>()
            .Select(s => new StatusCountDto(s, grouped.FirstOrDefault(g => g.Status == s)?.Count ?? 0))
            .ToList();

        var overdueQuery = visibleTasks.Where(t => t.DueDate != null && t.DueDate < today && t.Status != TaskItemStatus.Done);
        var overdueCount = await overdueQuery.CountAsync(ct);
        var overdue = await ToSummaries(overdueQuery.OrderBy(t => t.DueDate)).Take(ListLimit).ToListAsync(ct);

        var myTasks = await ToSummaries(visibleTasks
                .Where(t => t.AssigneeId == userId && t.Status != TaskItemStatus.Done)
                .OrderBy(t => t.DueDate == null)
                .ThenBy(t => t.DueDate)
                .ThenByDescending(t => t.Priority))
            .Take(ListLimit)
            .ToListAsync(ct);

        return new DashboardDto(
            projectCount,
            statusCounts.Sum(s => s.Count),
            overdueCount,
            statusCounts,
            overdue,
            myTasks);
    }

    private static IQueryable<TaskSummaryDto> ToSummaries(IQueryable<TaskItem> query) =>
        query.Select(t => new TaskSummaryDto(
            t.Id,
            t.ProjectId,
            t.Project.Name,
            t.Title,
            t.Status,
            t.Priority,
            t.DueDate,
            t.Assignee != null ? t.Assignee.DisplayName : null));
}
