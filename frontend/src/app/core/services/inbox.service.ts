import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AppNotification, Paged } from '../models/notification.models';

/** The signed-in user's in-app notifications (named "inbox" to stay clear of the snackbar NotificationService). */
@Injectable({ providedIn: 'root' })
export class InboxService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/notifications`;

  readonly unreadCount = signal(0);
  readonly items = signal<AppNotification[]>([]);

  refreshUnreadCount(): Observable<{ count: number }> {
    return this.http
      .get<{ count: number }>(`${this.baseUrl}/unread-count`)
      .pipe(tap((r) => this.unreadCount.set(r.count)));
  }

  loadLatest(pageSize = 10): Observable<Paged<AppNotification>> {
    const params = new HttpParams().set('page', 1).set('pageSize', pageSize);
    return this.http.get<Paged<AppNotification>>(this.baseUrl, { params }).pipe(tap((r) => this.items.set(r.items)));
  }

  markRead(notification: AppNotification): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${notification.id}/read`, null).pipe(
      tap(() => {
        if (!notification.isRead) this.unreadCount.update((c) => Math.max(0, c - 1));
        this.items.update((list) => list.map((n) => (n.id === notification.id ? { ...n, isRead: true } : n)));
      }),
    );
  }

  markAllRead(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/read-all`, null).pipe(
      tap(() => {
        this.unreadCount.set(0);
        this.items.update((list) => list.map((n) => ({ ...n, isRead: true })));
      }),
    );
  }

  /** A notification pushed over SignalR: show it without a round trip. */
  receive(notification: AppNotification): void {
    if (this.items().some((n) => n.id === notification.id)) return;
    this.items.update((list) => [notification, ...list].slice(0, 20));
    if (!notification.isRead) this.unreadCount.update((c) => c + 1);
  }
}
