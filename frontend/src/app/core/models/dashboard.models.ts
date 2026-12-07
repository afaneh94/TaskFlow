import { TaskPriority, TaskStatus } from './task.models';

export interface StatusCount {
  status: TaskStatus;
  count: number;
}

export interface TaskSummary {
  id: number;
  projectId: number;
  projectName: string;
  title: string;
  status: TaskStatus;
  priority: TaskPriority;
  dueDate: string | null;
  assigneeName: string | null;
}

export interface Dashboard {
  projectCount: number;
  totalTasks: number;
  overdueCount: number;
  statusCounts: StatusCount[];
  overdueTasks: TaskSummary[];
  myTasks: TaskSummary[];
}
