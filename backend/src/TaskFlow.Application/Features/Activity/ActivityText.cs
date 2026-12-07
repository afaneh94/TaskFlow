using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Activity;

/// <summary>Builds the human-readable activity summaries (rendered once, at write time).</summary>
internal static class ActivityText
{
    public static string Status(TaskItemStatus status) => status switch
    {
        TaskItemStatus.Todo => "To do",
        TaskItemStatus.InProgress => "In progress",
        TaskItemStatus.Review => "Review",
        TaskItemStatus.Done => "Done",
        _ => status.ToString()
    };

    public static string Quote(string title) => $"“{title}”";
}
