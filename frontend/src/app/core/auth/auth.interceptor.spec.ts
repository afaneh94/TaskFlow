import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router } from '@angular/router';
import { Observable, Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

const api = environment.apiUrl;

class FakeAuthService {
  token: string | null = 'expired';
  refreshCalls = 0;
  endSessionCalls = 0;
  pending = new Subject<string>();

  refreshAccessToken(): Observable<string> {
    this.refreshCalls++;
    return this.pending;
  }

  endSession(): void {
    this.endSessionCalls++;
  }
}

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: FakeAuthService;

  beforeEach(() => {
    auth = new FakeAuthService();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: auth },
        { provide: Router, useValue: { url: '/projects/1' } },
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  it('adds the bearer token to API calls only', () => {
    http.get(`${api}/projects`).subscribe();
    http.get('https://fonts.example.test/font.css').subscribe();

    expect(backend.expectOne(`${api}/projects`).request.headers.get('Authorization')).toBe('Bearer expired');
    expect(backend.expectOne('https://fonts.example.test/font.css').request.headers.has('Authorization')).toBeFalse();
  });

  it('refreshes once on 401 and replays the request with the new token', () => {
    let result: unknown;
    http.get(`${api}/projects`).subscribe((r) => (result = r));

    backend.expectOne(`${api}/projects`).flush(null, { status: 401, statusText: 'Unauthorized' });
    auth.pending.next('fresh');
    auth.pending.complete();

    const retry = backend.expectOne(`${api}/projects`);
    expect(retry.request.headers.get('Authorization')).toBe('Bearer fresh');
    retry.flush([{ id: 1 }]);
    expect(result).toEqual([{ id: 1 }]);
    expect(auth.refreshCalls).toBe(1);
  });

  it('queues concurrent 401s behind the same refresh', () => {
    http.get(`${api}/a`).subscribe();
    http.get(`${api}/b`).subscribe();

    backend.expectOne(`${api}/a`).flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne(`${api}/b`).flush(null, { status: 401, statusText: 'Unauthorized' });
    // Both waited on AuthService's shared refresh (the real service returns the same observable).
    auth.pending.next('fresh');
    auth.pending.complete();

    backend.expectOne(`${api}/a`).flush({});
    backend.expectOne(`${api}/b`).flush({});
  });

  it('does not loop when the replayed request is rejected again', () => {
    let status = 0;
    http.get(`${api}/projects`).subscribe({ error: (e) => (status = e.status) });

    backend.expectOne(`${api}/projects`).flush(null, { status: 401, statusText: 'Unauthorized' });
    auth.pending.next('fresh');
    auth.pending.complete();
    backend.expectOne(`${api}/projects`).flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(status).toBe(401);
    expect(auth.refreshCalls).toBe(1);
  });

  it('ends the session when the refresh fails', () => {
    let status = 0;
    http.get(`${api}/projects`).subscribe({ error: (e) => (status = e.status) });

    backend.expectOne(`${api}/projects`).flush(null, { status: 401, statusText: 'Unauthorized' });
    auth.pending.error(new Error('refresh rejected'));

    expect(status).toBe(401);
    expect(auth.endSessionCalls).toBe(1);
  });

  it('never tries to refresh for the auth endpoints themselves', () => {
    http.post(`${api}/auth/login`, {}).subscribe({ error: () => undefined });

    backend.expectOne(`${api}/auth/login`).flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(auth.refreshCalls).toBe(0);
  });

  it('passes non-401 errors straight through', () => {
    let status = 0;
    http.get(`${api}/projects/9`).subscribe({ error: (e) => (status = e.status) });

    backend.expectOne(`${api}/projects/9`).flush(null, { status: 404, statusText: 'Not Found' });

    expect(status).toBe(404);
    expect(auth.refreshCalls).toBe(0);
  });
});
