import { Component, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { filter, switchMap } from 'rxjs';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatDividerModule } from '@angular/material/divider';
import { TaskService } from '../../core/services/task.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProjectMember } from '../../core/models/project.models';
import { Comment, SaveTaskRequest, Task, TaskPriority, TaskStatus } from '../../core/models/task.models';
import { fromIsoDate, initials, PRIORITIES, STATUS_COLUMNS, toIsoDate } from '../../shared/task-meta';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../shared/confirm-dialog.component';

export interface TaskDialogData {
  projectId: number;
  task?: Task;
  defaultStatus: TaskStatus;
  members: ProjectMember[];
  isOwner: boolean;
  currentUserId: number;
}

export type TaskDialogResult = 'saved' | 'deleted' | undefined;

@Component({
  selector: 'app-task-dialog',
  imports: [
    DatePipe, ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule,
    MatDatepickerModule, MatButtonModule, MatIconModule, MatDividerModule,
  ],
  templateUrl: './task-dialog.component.html',
  styleUrl: './task-dialog.component.scss',
})
export class TaskDialogComponent implements OnInit {
  protected readonly data = inject<TaskDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject(MatDialogRef<TaskDialogComponent, TaskDialogResult>);
  private readonly dialog = inject(MatDialog);
  private readonly taskService = inject(TaskService);
  private readonly notifications = inject(NotificationService);

  protected readonly statuses = STATUS_COLUMNS;
  protected readonly priorities = PRIORITIES;
  protected readonly initials = initials;
  protected readonly isEdit = !!this.data.task;

  protected readonly saving = signal(false);
  protected readonly comments = signal<Comment[]>([]);
  protected readonly postingComment = signal(false);
  /** Set when the server rejected a save because the task changed since it was loaded (HTTP 409). */
  protected readonly conflict = signal(false);
  /** Concurrency token of the version the form is based on. */
  private rowVersion: string | null = this.data.task?.rowVersion ?? null;

  protected readonly form = inject(NonNullableFormBuilder).group({
    title: [this.data.task?.title ?? '', [Validators.required, Validators.maxLength(200)]],
    description: [this.data.task?.description ?? '', Validators.maxLength(4000)],
    status: [this.data.task?.status ?? this.data.defaultStatus],
    priority: [this.data.task?.priority ?? ('Medium' as TaskPriority)],
    dueDate: new FormControl<Date | null>(fromIsoDate(this.data.task?.dueDate ?? null)),
    assigneeId: new FormControl<number | null>(this.data.task?.assigneeId ?? null),
  });

  protected readonly commentControl = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(2000)] });

  ngOnInit(): void {
    if (this.data.task) {
      this.taskService.getComments(this.data.task.id).subscribe({
        next: (comments) => this.comments.set(comments),
        error: (err) => this.notifications.error(err, 'Could not load comments.'),
      });
    }
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.saving.set(true);

    const value = this.form.getRawValue();
    const request: SaveTaskRequest = {
      title: value.title,
      description: value.description || null,
      priority: value.priority,
      status: value.status,
      dueDate: toIsoDate(value.dueDate),
      assigneeId: value.assigneeId,
      rowVersion: this.rowVersion,
    };

    const call = this.data.task
      ? this.taskService.update(this.data.task.id, request)
      : this.taskService.create(this.data.projectId, request);

    this.conflict.set(false);
    call.subscribe({
      next: () => {
        this.notifications.success(this.isEdit ? 'Task updated' : 'Task created');
        this.dialogRef.close('saved');
      },
      error: (err: unknown) => {
        if (err instanceof HttpErrorResponse && err.status === 409) {
          // Someone saved this task after we opened it. Keep the user's edits on screen and let them decide.
          this.conflict.set(true);
        } else {
          this.notifications.error(err);
        }
        this.saving.set(false);
      },
    });
  }

  /** Conflict resolution: load the latest version, show it, and allow saving on top of it. */
  protected reloadLatest(): void {
    const task = this.data.task;
    if (!task) return;
    this.taskService.get(task.id).subscribe({
      next: (latest) => {
        this.rowVersion = latest.rowVersion;
        this.form.patchValue({
          title: latest.title,
          description: latest.description ?? '',
          status: latest.status,
          priority: latest.priority,
          dueDate: fromIsoDate(latest.dueDate),
          assigneeId: latest.assigneeId,
        });
        this.conflict.set(false);
        this.notifications.success('Loaded the latest version');
      },
      error: (err) => this.notifications.error(err),
    });
  }

  protected deleteTask(): void {
    const task = this.data.task;
    if (!task) return;

    const data: ConfirmDialogData = { title: 'Delete task?', message: `"${task.title}" and its comments will be deleted.` };
    this.dialog
      .open(ConfirmDialogComponent, { data })
      .afterClosed()
      .pipe(
        filter(Boolean),
        switchMap(() => this.taskService.delete(task.id)),
      )
      .subscribe({
        next: () => {
          this.notifications.success('Task deleted');
          this.dialogRef.close('deleted');
        },
        error: (err) => this.notifications.error(err),
      });
  }

  protected addComment(): void {
    const task = this.data.task;
    const body = this.commentControl.value.trim();
    if (!task || !body) return;

    this.postingComment.set(true);
    this.taskService.addComment(task.id, body).subscribe({
      next: (comment) => {
        this.comments.update((list) => [...list, comment]);
        this.commentControl.reset();
        this.postingComment.set(false);
      },
      error: (err) => {
        this.notifications.error(err);
        this.postingComment.set(false);
      },
    });
  }

  protected canDeleteComment(comment: Comment): boolean {
    return comment.authorId === this.data.currentUserId || this.data.isOwner;
  }

  protected deleteComment(comment: Comment): void {
    this.taskService.deleteComment(comment.id).subscribe({
      next: () => this.comments.update((list) => list.filter((c) => c.id !== comment.id)),
      error: (err) => this.notifications.error(err),
    });
  }
}
