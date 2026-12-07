import { TestBed } from '@angular/core/testing';
import { HubConnection, HubConnectionState } from '@microsoft/signalr';
import { AuthService } from '../auth/auth.service';
import { BoardEvent } from '../models/realtime.models';
import { HUB_CONNECTION_FACTORY, RealtimeService } from './realtime.service';

/** Minimal stand-in for HubConnection that lets tests raise server events and lifecycle callbacks. */
class FakeHubConnection {
  state = HubConnectionState.Disconnected;
  handlers = new Map<string, (payload: unknown) => void>();
  invocations: [string, ...unknown[]][] = [];
  reconnecting?: () => void;
  reconnected?: () => void;
  closed?: () => void;
  startError: Error | null = null;

  on(name: string, handler: (payload: unknown) => void): void {
    this.handlers.set(name, handler);
  }
  onreconnecting(cb: () => void): void {
    this.reconnecting = cb;
  }
  onreconnected(cb: () => void): void {
    this.reconnected = cb;
  }
  onclose(cb: () => void): void {
    this.closed = cb;
  }
  async start(): Promise<void> {
    if (this.startError) throw this.startError;
    this.state = HubConnectionState.Connected;
  }
  async stop(): Promise<void> {
    this.state = HubConnectionState.Disconnected;
  }
  async invoke(method: string, ...args: unknown[]): Promise<void> {
    this.invocations.push([method, ...args]);
  }
  raise(name: string, payload: unknown): void {
    this.handlers.get(name)?.(payload);
  }
}

describe('RealtimeService', () => {
  let fake: FakeHubConnection;
  let service: RealtimeService;
  let tokenFactory: (() => Promise<string>) | undefined;

  beforeEach(() => {
    fake = new FakeHubConnection();
    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: { getValidToken: async () => 'jwt', isAuthenticated: () => true } },
        {
          provide: HUB_CONNECTION_FACTORY,
          useValue: (factory: () => Promise<string>) => {
            tokenFactory = factory;
            return fake as unknown as HubConnection;
          },
        },
      ],
    });
    service = TestBed.inject(RealtimeService);
  });

  afterEach(async () => service.stop());

  it('connects with a fresh access token and reports the state', async () => {
    await service.start();

    expect(service.state()).toBe('connected');
    expect(await tokenFactory?.()).toBe('jwt');
  });

  it('joins project groups and re-joins them after a reconnect, then asks views to resync', async () => {
    let resyncs = 0;
    service.resynced$.subscribe(() => resyncs++);
    await service.start();
    await service.joinProject(5);

    fake.reconnecting?.();
    expect(service.state()).toBe('reconnecting');
    fake.invocations = [];
    fake.reconnected?.();
    await new Promise((resolve) => setTimeout(resolve));

    expect(fake.invocations).toEqual([['JoinProject', 5]]);
    expect(service.state()).toBe('connected');
    expect(resyncs).toBe(2); // initial connect + reconnect
  });

  it('remembers projects joined before the connection is up', async () => {
    await service.joinProject(9);
    expect(fake.invocations).toEqual([]);

    await service.start();

    expect(fake.invocations).toEqual([['JoinProject', 9]]);
  });

  it('turns server events into typed board events', async () => {
    const received: BoardEvent[] = [];
    service.boardEvents$.subscribe((e) => received.push(e));
    await service.start();

    fake.raise('TaskDeleted', { projectId: 1, actorId: 2, taskId: 3 });

    expect(received).toEqual([{ type: 'TaskDeleted', projectId: 1, actorId: 2, taskId: 3 }]);
  });

  it('stays usable when the first connection attempt fails', async () => {
    fake.startError = new Error('API down');

    await service.start();

    expect(service.state()).toBe('disconnected');
  });
});
