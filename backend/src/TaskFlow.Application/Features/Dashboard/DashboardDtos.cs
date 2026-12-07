using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Dashboard;

public sealed record StatusCountDto(TaskItemStatus Status, int Count);

public sealed record TaskSummaryDto(
    int Id,
    int ProjectId,
    string ProjectName,
    string Title,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateOnly? DueDate,
    string? AssigneeName);

public sealed record DashboardDto(
    int ProjectCount,
    int TotalTasks,
    int OverdueCount,
    IReadOnlyList<StatusCountDto> StatusCounts,
    IReadOnlyList<TaskSummaryDto> OverdueTasks,
    IReadOnlyList<TaskSummaryDto> MyTasks);
