using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Projects;

public sealed record SaveProjectRequest(string Name, string? Description);

public sealed record AddMemberRequest(string Email);

public sealed record ProjectSummaryDto(
    int Id,
    string Name,
    string? Description,
    ProjectRole MyRole,
    int MemberCount,
    int TaskCount,
    int DoneCount,
    DateTime CreatedAtUtc);

public sealed record ProjectMemberDto(int UserId, string Email, string DisplayName, ProjectRole Role, DateTime JoinedAtUtc);

public sealed record ProjectDetailDto(
    int Id,
    string Name,
    string? Description,
    ProjectRole MyRole,
    DateTime CreatedAtUtc,
    IReadOnlyList<ProjectMemberDto> Members);
