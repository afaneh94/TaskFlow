using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Paging;
using TaskFlow.Application.Common.Security;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Activity;

public sealed record ActivityDto(
    long Id,
    ActivityType Type,
    string Summary,
    int? TaskId,
    int ActorId,
    string ActorName,
    DateTime OccurredAtUtc);

public interface IActivityService
{
    Task<PagedResult<ActivityDto>> GetForProjectAsync(int projectId, PageRequest page, CancellationToken ct = default);
}

public sealed class ActivityService(IApplicationDbContext db, ProjectAccessGuard access) : IActivityService
{
    public async Task<PagedResult<ActivityDto>> GetForProjectAsync(int projectId, PageRequest page, CancellationToken ct = default)
    {
        await access.RequireMemberAsync(projectId, ct);

        return await db.ActivityLogs
            .AsNoTracking()
            .Where(a => a.ProjectId == projectId)
            .OrderByDescending(a => a.OccurredAtUtc)
            .ThenByDescending(a => a.Id)
            .Select(a => new ActivityDto(a.Id, a.Type, a.Summary, a.TaskId, a.ActorId, a.Actor.DisplayName, a.OccurredAtUtc))
            .ToPagedResultAsync(page, ct);
    }
}
