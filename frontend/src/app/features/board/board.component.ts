import { Component, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { debounceTime, filter, forkJoin, merge, Subject } from 'rxjs';
import { CdkDrag, CdkDragDrop, CdkDragPlaceholder, CdkDropList, CdkDropListGroup, moveItemInArray, transferArrayItem } from '@angular/cdk/drag-drop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ProjectService } from '../../core/services/project.service';
import { TaskService } from '../../core/services/task.service';
import { NotificationService } from '../../core/services/notification.service';
import { AuthService } from '../../core/auth/auth.service';
import { RealtimeService } from '../../core/realtime/realtime.service';
import { BoardEvent } from '../../core/models/realtime.models';
import { ProjectDetail } from '../../core/models/project.models';
import { Task, TaskStatus } from '../../core/models/task.models';
import { STATUS_COLUMNS } from '../../shared/task-meta';
import { TaskCardComponent } from './task-card.component';
import { TaskDialogComponent, TaskDialogData, TaskDialogResult } from './task-dialog.component';
import { MembersDialogComponent, MembersDialogData } from './members-dialog.component';
import { ActivityPanelComponent } from './activity-panel.component';

@Component({
  selector: 'app-board',
  imports: [
    RouterLink, CdkDropListGroup, CdkDropList, CdkDrag, CdkDragPlaceholder,
    MatButtonModule, MatIconModule, MatProgressBarModule, MatTooltipModule, TaskCardComponent, ActivityPanelComponent,
  ],
  templateUrl: './board.component.html',
  styleUrl: './board.component.scss',
})
export class BoardComponent {
  /** Route parameter bound via withComponentInputBinding(). */
  readonly id = input.required<string>();

  private readonly projectService = inject(ProjectService);
  private readonly taskService = inject(TaskService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  protected readonly realtime = inject(RealtimeService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly project = signal<ProjectDetail | null>(null);
  protected readonly tasks = signal<Task[]>([]);
  protected readonly loading = signal(true);
  protected readonly showActivity = signal(false);

  protected readonly projectId = computed(() => Number(this.id()));

  /** Tasks grouped per column, sorted by position. Recomputed whenever `tasks` changes. */
  protected readonly columns = computed(() => {
    const all = this.tasks();
    return STATUS_COLUMNS.map((column) => ({
      ...column,
      tasks: all.filter((t) => t.status === column.status).sort((a, b) => a.position - b.position),
    }));
  });

  /** Collapses bursts of live events (e.g. a teammate dragging several cards) into one refetch. */
  private readonly resync = new Subject<void>();

  constructor() {
    effect((onCleanup) => {
      const projectId = this.projectId();
      untracked(() => {
        this.load(projectId);
        void this.realtime.joinProject(projectId);
      });
      onCleanup(() => void this.realtime.leaveProject(projectId));
    });

    this.realtime.boardEvents$
      .pipe(filter((e) => e.projectId === this.projectId()), takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => this.apply(event));

    merge(this.resync, this.realtime.resynced$)
      .pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.reloadTasks());
  }

  protected drop(event: CdkDragDrop<Task[]>, targetStatus: TaskStatus): void {
    const sameColumn = event.previousContainer === event.container;
    if (sameColumn && event.previousIndex === event.currentIndex) return;

    const task: Task = event.item.data;
    const source = [...event.previousContainer.data];
    const target = sameColumn ? source : [...event.container.data];

    if (sameColumn) {
      moveItemInArray(source, event.previousIndex, event.currentIndex);
    } else {
      transferArrayItem(source, target, event.previousIndex, event.currentIndex);
    }

    // Optimistic update: renumber both affected columns locally, then persist.
    const changes = new Map<number, Task>();
    source.forEach((t, i) => changes.set(t.id, { ...t, position: i }));
    target.forEach((t, i) => changes.set(t.id, { ...t, status: targetStatus, position: i }));
    this.tasks.update((all) => all.map((t) => changes.get(t.id) ?? t));

    this.taskService.move(task.id, { status: targetStatus, position: event.currentIndex }).subscribe({
      next: (updated) => this.upsert(updated),
      error: (err) => {
        this.notifications.error(err, 'Could not move the task.');
        this.load(this.projectId());
      },
    });
  }

  protected openTask(task?: Task, defaultStatus: TaskStatus = 'Todo'): void {
    const project = this.project();
    if (!project) return;

    const data: TaskDialogData = {
      projectId: project.id,
      task,
      defaultStatus,
      members: project.members,
      isOwner: project.myRole === 'Owner',
      currentUserId: this.auth.currentUser()?.id ?? 0,
    };

    this.dialog
      .open<TaskDialogComponent, TaskDialogData, TaskDialogResult>(TaskDialogComponent, {
        data,
        width: '720px',
        maxWidth: '95vw',
        autoFocus: task ? false : 'first-tabbable',
      })
      .afterClosed()
      .subscribe((result) => {
        // Comments can change the comment count even when the task itself was not saved.
        if (result || task) this.reloadTasks();
      });
  }

  protected openMembers(): void {
    const project = this.project();
    if (!project) return;

    this.dialog
      .open<MembersDialogComponent, MembersDialogData, boolean>(MembersDialogComponent, {
        data: { project },
        width: '520px',
        maxWidth: '95vw',
      })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.load(project.id);
      });
  }

  /**
   * Applies a teammate's change. Creates and edits carry the full task, so they are merged in place. Moves and
   * deletes renumber sibling cards (and bump their row versions) on the server, so those trigger a debounced refetch
   * of the board instead of trying to replay the server's ordering logic here.
   */
  private apply(event: BoardEvent): void {
    switch (event.type) {
      case 'TaskCreated':
      case 'TaskUpdated':
        this.upsert(event.task);
        break;
      case 'TaskMoved':
      case 'TaskDeleted':
        this.resync.next();
        break;
      case 'CommentAdded':
        if (event.actorId !== this.auth.currentUser()?.id) {
          this.tasks.update((all) =>
            all.map((t) => (t.id === event.comment.taskId ? { ...t, commentCount: t.commentCount + 1 } : t)),
          );
        }
        break;
    }
  }

  private upsert(task: Task): void {
    this.tasks.update((all) => (all.some((t) => t.id === task.id) ? all.map((t) => (t.id === task.id ? task : t)) : [...all, task]));
  }

  private load(projectId: number): void {
    this.loading.set(true);
    forkJoin({
      project: this.projectService.get(projectId),
      tasks: this.taskService.getByProject(projectId),
    }).subscribe({
      next: ({ project, tasks }) => {
        this.project.set(project);
        this.tasks.set(tasks);
        this.loading.set(false);
      },
      error: (err) => {
        this.notifications.error(err, 'Could not load the board.');
        void this.router.navigate(['/projects']);
      },
    });
  }

  private reloadTasks(): void {
    this.taskService.getByProject(this.projectId()).subscribe({
      next: (tasks) => this.tasks.set(tasks),
      error: (err) => this.notifications.error(err),
    });
  }
}
