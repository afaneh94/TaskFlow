using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Common.Security;

/// <summary>
/// Centralises project-level authorization.
/// Non-members get a 404 (the project's existence is not leaked); members lacking the owner role get a 403.
/// </summary>
public sealed class ProjectAccessGuard(IApplicationDbContext db, ICurrentUserService currentUser)
{
    public async Task<ProjectRole> RequireMemberAsync(int projectId, CancellationToken ct = default)
    {
        var role = await db.ProjectMembers
            .Where(m => m.ProjectId == projectId && m.UserId == currentUser.UserId)
            .Select(m => (ProjectRole?)m.Role)
            .FirstOrDefaultAsync(ct);

        return role ?? throw new NotFoundException("Project", projectId);
    }

    public async Task RequireOwnerAsync(int projectId, string action, CancellationToken ct = default)
    {
        var role = await RequireMemberAsync(projectId, ct);
        if (role != ProjectRole.Owner)
        {
            throw new ForbiddenException($"Only the project owner can {action}.");
        }
    }
}
