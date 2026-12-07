namespace TaskFlow.Domain.Enums;

/// <summary>Kanban column a task currently lives in.</summary>
public enum TaskItemStatus
{
    Todo = 0,
    InProgress = 1,
    Review = 2,
    Done = 3
}
