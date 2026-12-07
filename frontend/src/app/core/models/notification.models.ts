export type NotificationType = 'DueSoon' | 'Overdue';

export interface AppNotification {
  id: number;
  type: NotificationType;
  taskId: number;
  projectId: number;
  message: string;
  dueDate: string;
  createdAtUtc: string;
  isRead: boolean;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasNextPage: boolean;
}
