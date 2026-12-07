export type TaskStatus = 'Todo' | 'InProgress' | 'Review' | 'Done';
export type TaskPriority = 'Low' | 'Medium' | 'High' | 'Critical';

export interface Task {
  id: number;
  projectId: number;
  title: string;
  description: string | null;
  status: TaskStatus;
  priority: TaskPriority;
  /** ISO date (yyyy-MM-dd) or null. */
  dueDate: string | null;
  position: number;
  assigneeId: number | null;
  assigneeName: string | null;
  createdById: number;
  createdByName: string;
  commentCount: number;
  isOverdue: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  /** Opaque concurrency token; send it back when updating. */
  rowVersion: string;
}

export interface SaveTaskRequest {
  title: string;
  description: string | null;
  priority: TaskPriority;
  dueDate: string | null;
  assigneeId: number | null;
  status?: TaskStatus | null;
  rowVersion?: string | null;
}

export interface MoveTaskRequest {
  status: TaskStatus;
  position: number;
}

export interface Comment {
  id: number;
  taskId: number;
  authorId: number;
  authorName: string;
  body: string;
  createdAtUtc: string;
}
