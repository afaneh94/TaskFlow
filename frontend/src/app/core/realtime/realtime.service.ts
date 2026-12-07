import { inject, Injectable, InjectionToken, OnDestroy, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { Observable, Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { AppNotification } from '../models/notification.models';
import { BoardEvent, ConnectionState } from '../models/realtime.models';

/** Builds the hub connection; swapped for a fake in unit tests. */
export const HUB_CONNECTION_FACTORY = new InjectionToken<(tokenFactory: () => Promise<string>) => HubConnection>(
  'HUB_CONNECTION_FACTORY',
  {
    providedIn: 'root',
    factory: () => (tokenFactory) =>
      new HubConnectionBuilder()
        .withUrl(environment.hubUrl, { accessTokenFactory: tokenFactory })
        // Back off on transient drops; after the last delay we give up and fall back to manual restarts.
        .withAutomaticReconnect([0, 2_000, 5_000, 10_000, 30_000])
        .configureLogging(environment.production ? LogLevel.Warning : LogLevel.Information)
        .build(),
  },
);

const BOARD_EVENTS = ['TaskCreated', 'TaskUpdated', 'TaskMoved', 'TaskDeleted', 'CommentAdded'] as const;
const RESTART_DELAY_MS = 15_000;

/**
 * One SignalR connection per signed-in session. Components join/leave project groups and subscribe to typed event
 * streams. Group membership is server-side state that a reconnect loses, so joined projects are re-joined after every
 * reconnect and {@link resynced$} tells views to refetch whatever they may have missed while offline.
 */
@Injectable({ providedIn: 'root' })
export class RealtimeService implements OnDestroy {
  private readonly auth = inject(AuthService);
  private readonly createConnection = inject(HUB_CONNECTION_FACTORY);

  private connection: HubConnection | null = null;
  private readonly joinedProjects = new Set<number>();
  private restartTimer: ReturnType<typeof setTimeout> | undefined;

  private readonly boardEvents = new Subject<BoardEvent>();
  private readonly notifications = new Subject<AppNotification>();
  private readonly resynced = new Subject<void>();

  readonly state = signal<ConnectionState>('disconnected');
  readonly boardEvents$: Observable<BoardEvent> = this.boardEvents.asObservable();
  readonly notifications$: Observable<AppNotification> = this.notifications.asObservable();
  readonly resynced$: Observable<void> = this.resynced.asObservable();

  async start(): Promise<void> {
    if (this.connection) return;

    const connection = this.createConnection(async () => (await this.auth.getValidToken()) ?? '');
    this.connection = connection;

    for (const type of BOARD_EVENTS) {
      connection.on(type, (payload: Omit<BoardEvent, 'type'>) => this.boardEvents.next({ ...payload, type } as BoardEvent));
    }
    connection.on('NotificationCreated', (n: AppNotification) => this.notifications.next(n));

    connection.onreconnecting(() => this.state.set('reconnecting'));
    connection.onreconnected(() => void this.afterConnected());
    connection.onclose(() => {
      this.state.set('disconnected');
      this.scheduleRestart();
    });

    await this.connect();
  }

  async stop(): Promise<void> {
    clearTimeout(this.restartTimer);
    const connection = this.connection;
    this.connection = null;
    this.joinedProjects.clear();
    this.state.set('disconnected');
    await connection?.stop();
  }

  async joinProject(projectId: number): Promise<void> {
    this.joinedProjects.add(projectId);
    if (this.connection?.state === HubConnectionState.Connected) {
      await this.connection.invoke('JoinProject', projectId);
    }
  }

  async leaveProject(projectId: number): Promise<void> {
    this.joinedProjects.delete(projectId);
    if (this.connection?.state === HubConnectionState.Connected) {
      await this.connection.invoke('LeaveProject', projectId).catch(() => undefined);
    }
  }

  ngOnDestroy(): void {
    void this.stop();
  }

  private async connect(): Promise<void> {
    if (!this.connection) return;
    this.state.set('connecting');
    try {
      await this.connection.start();
      await this.afterConnected();
    } catch {
      this.state.set('disconnected');
      this.scheduleRestart();
    }
  }

  private async afterConnected(): Promise<void> {
    this.state.set('connected');
    const connection = this.connection;
    if (!connection) return;
    await Promise.all([...this.joinedProjects].map((id) => connection.invoke('JoinProject', id).catch(() => undefined)));
    this.resynced.next();
  }

  /** Automatic reconnect gives up eventually (e.g. API down for minutes); keep trying while signed in. */
  private scheduleRestart(): void {
    clearTimeout(this.restartTimer);
    if (!this.connection || !this.auth.isAuthenticated()) return;
    this.restartTimer = setTimeout(() => void this.connect(), RESTART_DELAY_MS);
  }
}
