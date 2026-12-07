using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Common.Security;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Projects;

public interface IProjectService
{
    Task<IReadOnlyList<ProjectSummaryDto>> GetMyProjectsAsync(CancellationToken ct = default);
    Task<ProjectDetailDto> GetByIdAsync(int projectId, CancellationToken ct = default);
    Task<ProjectDetailDto> CreateAsync(SaveProjectRequest request, CancellationToken ct = default);
    Task<ProjectDetailDto> UpdateAsync(int projectId, SaveProjectRequest request, CancellationToken ct = default);
    Task DeleteAsync(int projectId, CancellationToken ct = default);
    Task<ProjectMemberDto> AddMemberAsync(int projectId, AddMemberRequest request, CancellationToken ct = default);
    Task RemoveMemberAsync(int projectId, int userId, CancellationToken ct = default);
}

public sealed class ProjectService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    ProjectAccessGuard access,
    IValidator<SaveProjectRequest> saveValidator,
    IValidator<AddMemberRequest> addMemberValidator) : IProjectService
{
    public async Task<IReadOnlyList<ProjectSummaryDto>> GetMyProjectsAsync(CancellationToken ct = default)
    {
        var userId = currentUser.UserId;

        return await db.ProjectMembers
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderByDescending(m => m.Project.CreatedAtUtc)
            .Select(m => new ProjectSummaryDto(
                m.Project.Id,
                m.Project.Name,
                m.Project.Description,
                m.Role,
                m.Project.Members.Count,
                m.Project.Tasks.Count,
                m.Project.Tasks.Count(t => t.Status == TaskItemStatus.Done),
                m.Project.CreatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<ProjectDetailDto> GetByIdAsync(int projectId, CancellationToken ct = default)
    {
        var myRole = await access.RequireMemberAsync(projectId, ct);

        var project = await db.Projects
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Description,
                p.CreatedAtUtc,
                Members = p.Members
                    .OrderBy(m => m.Role)
                    .ThenBy(m => m.User.DisplayName)
                    .Select(m => new ProjectMemberDto(m.UserId, m.User.Email, m.User.DisplayName, m.Role, m.JoinedAtUtc))
                    .ToList()
            })
            .FirstAsync(ct);

        return new ProjectDetailDto(project.Id, project.Name, project.Description, myRole, project.CreatedAtUtc, project.Members);
    }

    public async Task<ProjectDetailDto> CreateAsync(SaveProjectRequest request, CancellationToken ct = default)
    {
        await saveValidator.ValidateAndThrowAsync(request, ct);

        var project = new Project
        {
            Name = request.Name.Trim(),
            Description = request.Description?.Trim()
        };
        project.AddMember(currentUser.UserId, ProjectRole.Owner);

        db.Projects.Add(project);
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(project.Id, ct);
    }

    public async Task<ProjectDetailDto> UpdateAsync(int projectId, SaveProjectRequest request, CancellationToken ct = default)
    {
        await access.RequireOwnerAsync(projectId, "edit the project", ct);
        await saveValidator.ValidateAndThrowAsync(request, ct);

        var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
        project.Name = request.Name.Trim();
        project.Description = request.Description?.Trim();
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(projectId, ct);
    }

    public async Task DeleteAsync(int projectId, CancellationToken ct = default)
    {
        await access.RequireOwnerAsync(projectId, "delete the project", ct);

        var project = await db.Projects.FirstAsync(p => p.Id == projectId, ct);
        db.Projects.Remove(project);
        await db.SaveChangesAsync(ct);
    }

    public async Task<ProjectMemberDto> AddMemberAsync(int projectId, AddMemberRequest request, CancellationToken ct = default)
    {
        await access.RequireOwnerAsync(projectId, "invite members", ct);
        await addMemberValidator.ValidateAndThrowAsync(request, ct);

        var email = AuthService.NormalizeEmail(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct)
                   ?? throw new NotFoundException($"No registered user with email '{email}'.");

        if (await db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == user.Id, ct))
        {
            throw new ConflictException($"{user.DisplayName} is already a member of this project.");
        }

        var member = new ProjectMember
        {
            ProjectId = projectId,
            UserId = user.Id,
            Role = ProjectRole.Member,
            JoinedAtUtc = DateTime.UtcNow
        };
        db.ProjectMembers.Add(member);
        db.ActivityLogs.Add(ActivityLog.Create(projectId, currentUser.UserId, ActivityType.MemberAdded,
            $"added {user.DisplayName} to the project"));
        await db.SaveChangesAsync(ct);

        return new ProjectMemberDto(user.Id, user.Email, user.DisplayName, member.Role, member.JoinedAtUtc);
    }

    public async Task RemoveMemberAsync(int projectId, int userId, CancellationToken ct = default)
    {
        await access.RequireOwnerAsync(projectId, "remove members", ct);

        var member = await db.ProjectMembers.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId, ct)
                     ?? throw new NotFoundException("Project member", userId);

        if (member.Role == ProjectRole.Owner)
        {
            throw new ConflictException("The project owner cannot be removed.");
        }

        // Unassign the leaving member's tasks so no task points at a non-member.
        var assignedTasks = await db.Tasks
            .Where(t => t.ProjectId == projectId && t.AssigneeId == userId)
            .ToListAsync(ct);
        foreach (var task in assignedTasks)
        {
            task.AssigneeId = null;
        }

        db.ProjectMembers.Remove(member);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync(ct);
        db.ActivityLogs.Add(ActivityLog.Create(projectId, currentUser.UserId, ActivityType.MemberRemoved,
            $"removed {name} from the project"));
        await db.SaveChangesAsync(ct);
    }
}
