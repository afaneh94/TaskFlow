import { Component, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { debounceTime, filter, merge } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ActivityService } from '../../core/services/activity.service';
import { RealtimeService } from '../../core/realtime/realtime.service';
import { Activity, ActivityType } from '../../core/models/activity.models';
import { initials } from '../../shared/task-meta';

const ICONS: Record<ActivityType, string> = {
  TaskCreated: 'add_task',
  TaskUpdated: 'edit',
  TaskMoved: 'swap_horiz',
  TaskAssigned: 'person',
  TaskDeleted: 'delete',
  CommentAdded: 'chat_bubble_outline',
  MemberAdded: 'person_add',
  MemberRemoved: 'person_remove',
};

/** The project's audit trail, newest first, paged with "Load more" and refreshed when the board changes live. */
@Component({
  selector: 'app-activity-panel',
  imports: [DatePipe, MatButtonModule, MatIconModule, MatProgressBarModule],
  template: `
    <header class="panel-header">
      <h2>Activity</h2>
    </header>
    @if (loading() && items().length === 0) {
      <mat-progress-bar mode="indeterminate" />
    }
    <ol class="feed" aria-label="Project activity">
      @for (a of items(); track a.id) {
        <li class="entry">
          <span class="avatar" aria-hidden="true">{{ initials(a.actorName) }}</span>
          <div class="text">
            <div><strong>{{ a.actorName }}</strong> {{ a.summary }}</div>
            <div class="when"><mat-icon inline>{{ icon(a) }}</mat-icon> {{ a.occurredAtUtc | date: 'MMM d, HH:mm' }}</div>
          </div>
        </li>
      } @empty {
        @if (!loading()) { <li class="empty">No activity yet.</li> }
      }
    </ol>
    @if (hasMore()) {
      <button mat-button class="more" (click)="loadMore()" [disabled]="loading()">Load more</button>
    }
  `,
  styles: `
    :host { display: block; background: var(--tf-surface); border: 1px solid var(--tf-border); border-radius: 10px; padding: 12px; }
    .panel-header h2 { font-size: 15px; margin: 0 0 8px; }
    .feed { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 12px; max-height: 70vh; overflow-y: auto; }
    .entry { display: flex; gap: 10px; font-size: 13px; line-height: 1.4; }
    .avatar { flex: none; display: inline-grid; place-items: center; width: 26px; height: 26px; border-radius: 50%;
      background: var(--tf-primary-soft); color: var(--tf-primary); font-size: 11px; font-weight: 600; }
    .when { color: var(--tf-muted); font-size: 12px; display: flex; align-items: center; gap: 4px; }
    .empty { color: var(--tf-muted); font-size: 13px; }
    .more { width: 100%; margin-top: 8px; }
  `,
})
export class ActivityPanelComponent {
  readonly projectId = input.required<number>();

  private readonly activityService = inject(ActivityService);
  private readonly realtime = inject(RealtimeService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly items = signal<Activity[]>([]);
  protected readonly loading = signal(false);
  protected readonly hasMore = signal(false);
  protected readonly initials = initials;
  private page = 1;

  constructor() {
    effect(() => this.reload(this.projectId()));

    // Any live change (or a reconnect that may have missed some) refreshes the first page.
    merge(
      this.realtime.boardEvents$.pipe(filter((e) => e.projectId === this.projectId())),
      this.realtime.resynced$,
    )
      .pipe(debounceTime(400), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.reload(this.projectId()));
  }

  protected icon(a: Activity): string {
    return ICONS[a.type];
  }

  protected loadMore(): void {
    this.fetch(this.projectId(), this.page + 1, true);
  }

  private reload(projectId: number): void {
    this.fetch(projectId, 1, false);
  }

  private fetch(projectId: number, page: number, append: boolean): void {
    this.loading.set(true);
    this.activityService.getForProject(projectId, page).subscribe({
      next: (result) => {
        this.page = result.page;
        // Offset paging over a feed that grows at the top can repeat an entry; drop duplicates by id.
        this.items.update((current) =>
          append ? [...current, ...result.items.filter((i) => !current.some((c) => c.id === i.id))] : result.items,
        );
        this.hasMore.set(result.hasNextPage);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
