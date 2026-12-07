import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { Subject } from 'rxjs';
import { environment } from '../../environments/environment';
import { RealtimeService } from '../core/realtime/realtime.service';
import { AppNotification } from '../core/models/notification.models';
import { NotificationBellComponent } from './notification-bell.component';

describe('NotificationBellComponent', () => {
  let fixture: ComponentFixture<NotificationBellComponent>;
  let http: HttpTestingController;
  const pushes = new Subject<AppNotification>();

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [NotificationBellComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        provideNoopAnimations(),
        { provide: RealtimeService, useValue: { notifications$: pushes.asObservable() } },
      ],
    });
    fixture = TestBed.createComponent(NotificationBellComponent);
    http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
  });

  afterEach(() => fixture.destroy());

  const badge = (): HTMLElement | null =>
    (fixture.nativeElement as HTMLElement).querySelector('.mat-badge-content');

  it('loads the unread count on start and shows it as a badge', () => {
    http.expectOne(`${environment.apiUrl}/notifications/unread-count`).flush({ count: 3 });
    fixture.detectChanges();

    expect(badge()?.textContent?.trim()).toBe('3');
  });

  it('bumps the badge when a notification is pushed over SignalR', () => {
    http.expectOne(`${environment.apiUrl}/notifications/unread-count`).flush({ count: 0 });

    pushes.next({
      id: 11, type: 'Overdue', taskId: 1, projectId: 1, message: 'late', dueDate: '2030-01-01',
      createdAtUtc: '2030-01-01T00:00:00Z', isRead: false,
    });
    fixture.detectChanges();

    expect(badge()?.textContent?.trim()).toBe('1');
    const label = (fixture.nativeElement as HTMLElement).querySelector('button')?.getAttribute('aria-label');
    expect(label).toBe('Notifications, 1 unread');
  });
});
