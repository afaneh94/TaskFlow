import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { AppNotification } from '../models/notification.models';
import { InboxService } from './inbox.service';

const notification = (id: number, isRead = false): AppNotification => ({
  id,
  type: 'DueSoon',
  taskId: 1,
  projectId: 1,
  message: `n${id}`,
  dueDate: '2030-01-01',
  createdAtUtc: '2030-01-01T00:00:00Z',
  isRead,
});

describe('InboxService', () => {
  let service: InboxService;
  let http: HttpTestingController;
  const url = `${environment.apiUrl}/notifications`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(InboxService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('tracks the unread count from the API', () => {
    service.refreshUnreadCount().subscribe();
    http.expectOne(`${url}/unread-count`).flush({ count: 4 });

    expect(service.unreadCount()).toBe(4);
  });

  it('marking one notification read decrements the badge once', () => {
    service.unreadCount.set(2);
    service.items.set([notification(1)]);

    service.markRead(notification(1)).subscribe();
    http.expectOne(`${url}/1/read`).flush(null);

    expect(service.unreadCount()).toBe(1);
    expect(service.items()[0]?.isRead).toBeTrue();
  });

  it('pushed notifications are shown immediately and de-duplicated', () => {
    service.receive(notification(7));
    service.receive(notification(7));

    expect(service.items().length).toBe(1);
    expect(service.unreadCount()).toBe(1);
  });

  it('mark all read clears the badge', () => {
    service.unreadCount.set(3);
    service.items.set([notification(1), notification(2)]);

    service.markAllRead().subscribe();
    http.expectOne(`${url}/read-all`).flush(null);

    expect(service.unreadCount()).toBe(0);
    expect(service.items().every((n) => n.isRead)).toBeTrue();
  });
});
