import { Component, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Task } from '../../core/models/task.models';
import { initials } from '../../shared/task-meta';

@Component({
  selector: 'app-task-card',
  imports: [DatePipe, MatIconModule, MatTooltipModule],
  template: `
    @let t = task();
    <div class="title">{{ t.title }}</div>
    <div class="meta">
      <span class="priority priority-{{ t.priority }}">{{ t.priority }}</span>
      @if (t.dueDate) {
        <span class="due" [class.overdue]="t.isOverdue" [matTooltip]="t.isOverdue ? 'Overdue' : 'Due date'">
          <mat-icon inline>{{ t.isOverdue ? 'warning' : 'event' }}</mat-icon>{{ t.dueDate | date: 'MMM d' }}
        </span>
      }
      @if (t.commentCount > 0) {
        <span class="comments" [matTooltip]="t.commentCount + ' comments'">
          <mat-icon inline>chat_bubble_outline</mat-icon>{{ t.commentCount }}
        </span>
      }
      <span class="spacer"></span>
      <span class="avatar" [class.unassigned]="!t.assigneeName" [matTooltip]="t.assigneeName ?? 'Unassigned'">
        {{ t.assigneeName ? initials(t.assigneeName) : '–' }}
      </span>
    </div>
  `,
  styles: `
    :host { display: block; }
    .title { font-size: 14px; line-height: 1.35; margin-bottom: 10px; word-break: break-word; }
    .meta { display: flex; align-items: center; gap: 8px; font-size: 12px; color: var(--tf-muted); }
    .due, .comments { display: inline-flex; align-items: center; gap: 2px; }
    .due.overdue { color: var(--tf-danger); font-weight: 500; }
    .spacer { flex: 1; }
    .avatar { display: inline-grid; place-items: center; width: 26px; height: 26px; border-radius: 50%;
      background: var(--tf-primary); color: #fff; font-size: 11px; font-weight: 600; }
    .avatar.unassigned { background: #e4e7ec; color: var(--tf-muted); }
  `,
})
export class TaskCardComponent {
  readonly task = input.required<Task>();
  protected readonly initials = initials;
}
