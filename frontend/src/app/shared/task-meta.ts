import { TaskPriority, TaskStatus } from '../core/models/task.models';

export interface StatusColumn {
  status: TaskStatus;
  label: string;
}

/** Board columns in display order. */
export const STATUS_COLUMNS: readonly StatusColumn[] = [
  { status: 'Todo', label: 'To do' },
  { status: 'InProgress', label: 'In progress' },
  { status: 'Review', label: 'Review' },
  { status: 'Done', label: 'Done' },
];

export const PRIORITIES: readonly TaskPriority[] = ['Low', 'Medium', 'High', 'Critical'];

export function statusLabel(status: TaskStatus): string {
  return STATUS_COLUMNS.find((c) => c.status === status)?.label ?? status;
}

/** Converts a Date to an ISO calendar date (yyyy-MM-dd) using local time, avoiding UTC day shifts. */
export function toIsoDate(date: Date | null): string | null {
  if (!date) return null;
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** Parses an ISO calendar date (yyyy-MM-dd) as a local Date. */
export function fromIsoDate(value: string | null): Date | null {
  if (!value) return null;
  const [y = NaN, m = NaN, d = NaN] = value.split('-').map(Number);
  if ([y, m, d].some(Number.isNaN)) return null;
  return new Date(y, m - 1, d);
}

export function initials(name: string | null | undefined): string {
  if (!name) return '?';
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part.charAt(0).toUpperCase())
    .join('');
}
