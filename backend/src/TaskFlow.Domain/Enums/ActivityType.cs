namespace TaskFlow.Domain.Enums;

public enum ActivityType
{
    TaskCreated = 0,
    TaskUpdated = 1,
    TaskMoved = 2,
    TaskAssigned = 3,
    TaskDeleted = 4,
    CommentAdded = 5,
    MemberAdded = 6,
    MemberRemoved = 7
}
