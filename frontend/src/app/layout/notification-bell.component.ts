import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { Router } from '@angular/router';
import { interval, startWith, switchMap } from 'rxjs';
import { MatBadgeModule } from '@angular/material/badge';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { InboxService } from '../core/services/inbox.service';
import { RealtimeService } from '../core/realtime/realtime.service';
import { AppNotification } from '../core/models/notification.models';

/** Poll as a safety net for missed pushes (e.g. while offline); pushes make the badge instant. */
const POLL_INTERVAL_MS = 60_000;

@Component({
  selector: 'app-notification-bell',
  imports: [DatePipe, MatBadgeModule, MatButtonModule, MatIconModule, MatMenuModule, MatTooltipModule],
  template: `
    <button mat-icon-button [matMenuTriggerFor]="menu" (menuOpened)="open()" matTooltip="Notifications"
            [attr.aria-label]="'Notifications, ' + inbox.unreadCount() + ' unread'" data-testid="notification-bell">
      <mat-icon [matBadge]="inbox.unreadCount()" [matBadgeHidden]="inbox.unreadCount() === 0" matBadgeColor="warn"
                matBadgeSize="small" aria-hidden="false">notifications</mat-icon>
    </button>
    <mat-menu #menu="matMenu" xPosition="before" class="notification-menu">
      <div class="menu-header" (click)="$event.stopPropagation()" (keydown)="$event.stopPropagation()" tabindex="-1">
        <strong>Notifications</strong>
        @if (inbox.unreadCount() > 0) {
          <button mat-button (click)="markAllRead()">Mark all read</button>
        }
      </div>
      @for (n of inbox.items(); track n.id) {
        <button mat-menu-item class="item" [class.unread]="!n.isRead" (click)="select(n)">
          <mat-icon [class.overdue]="n.type === 'Overdue'">{{ n.type === 'Overdue' ? 'warning' : 'schedule' }}</mat-icon>
          <span class="text">
            <span class="message">{{ n.message }}</span>
            <span class="when">{{ n.createdAtUtc | date: 'MMM d, HH:mm' }}</span>
          </span>
        </button>
      } @empty {
        <div class="empty">You're all caught up.</div>
      }
    </mat-menu>
  `,
  styles: `
    .menu-header { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 4px 8px 4px 16px; min-width: 300px; }
    .item { height: auto; min-height: 56px; line-height: 1.3; white-space: normal; }
    .item.unread { background: var(--tf-primary-soft); }
    .text { display: flex; flex-direction: column; padding: 6px 0; }
    .message { font-size: 13px; }
    .when { font-size: 11px; color: var(--tf-muted); }
    .overdue { color: var(--tf-danger); }
    .empty { padding: 12px 16px; color: var(--tf-muted); font-size: 13px; }
  `,
})
export class NotificationBellComponent implements OnInit {
  protected readonly inbox = inject(InboxService);
  private readonly realtime = inject(RealtimeService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  ngOnInit(): void {
    interval(POLL_INTERVAL_MS)
      .pipe(startWith(0), switchMap(() => this.inbox.refreshUnreadCount()), takeUntilDestroyed(this.destroyRef))
      .subscribe({ error: () => undefined });

    this.realtime.notifications$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((n) => this.inbox.receive(n));
  }

  protected open(): void {
    this.inbox.loadLatest().subscribe({ error: () => undefined });
  }

  protected select(notification: AppNotification): void {
    const navigate = () => void this.router.navigate(['/projects', notification.projectId]);
    if (notification.isRead) {
      navigate();
      return;
    }
    this.inbox.markRead(notification).subscribe({ next: navigate, error: navigate });
  }

  protected markAllRead(): void {
    this.inbox.markAllRead().subscribe({ error: () => undefined });
  }
}
