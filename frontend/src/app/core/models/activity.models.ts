export type ActivityType =
  | 'TaskCreated'
  | 'TaskUpdated'
  | 'TaskMoved'
  | 'TaskAssigned'
  | 'TaskDeleted'
  | 'CommentAdded'
  | 'MemberAdded'
  | 'MemberRemoved';

export interface Activity {
  id: number;
  type: ActivityType;
  summary: string;
  taskId: number | null;
  actorId: number;
  actorName: string;
  occurredAtUtc: string;
}
