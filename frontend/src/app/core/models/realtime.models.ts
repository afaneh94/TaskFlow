import { AppNotification } from './notification.models';
import { Comment, Task } from './task.models';

interface BoardEventBase {
  projectId: number;
  /** User who made the change; lets clients treat their own echoes differently. */
  actorId: number;
}

export type BoardEvent =
  | (BoardEventBase & { type: 'TaskCreated' | 'TaskUpdated' | 'TaskMoved'; task: Task })
  | (BoardEventBase & { type: 'TaskDeleted'; taskId: number })
  | (BoardEventBase & { type: 'CommentAdded'; comment: Comment });

export type ConnectionState = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

export interface RealtimeHandlers {
  board(event: BoardEvent): void;
  notification(notification: AppNotification): void;
}
