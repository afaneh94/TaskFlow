import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthResponse } from '../models/auth.models';
import { AuthService } from './auth.service';

const api = environment.apiUrl;

function authResponse(token = 'access-1', minutes = 15): AuthResponse {
  return {
    accessToken: token,
    expiresAtUtc: new Date(Date.now() + minutes * 60_000).toISOString(),
    user: { id: 7, email: 'ada@example.test', displayName: 'Ada' },
  };
}

describe('AuthService', () => {
  let service: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    service = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('keeps the access token in memory only and sends credentials for the refresh cookie', () => {
    service.login({ email: 'ada@example.test', password: 'x' }).subscribe();

    const req = http.expectOne(`${api}/auth/login`);
    expect(req.request.withCredentials).toBeTrue();
    req.flush(authResponse());

    expect(service.token).toBe('access-1');
    expect(service.currentUser()?.displayName).toBe('Ada');
    expect(JSON.stringify({ ...localStorage })).not.toContain('access-1');
  });

  it('shares one refresh request between concurrent callers', () => {
    const tokens: string[] = [];
    service.refreshAccessToken().subscribe((t) => tokens.push(t));
    service.refreshAccessToken().subscribe((t) => tokens.push(t));

    http.expectOne(`${api}/auth/refresh`).flush(authResponse('access-2'));

    expect(tokens).toEqual(['access-2', 'access-2']);
    expect(service.token).toBe('access-2');
  });

  it('starts a new refresh once the previous one has completed', () => {
    service.refreshAccessToken().subscribe();
    http.expectOne(`${api}/auth/refresh`).flush(authResponse('a'));

    service.refreshAccessToken().subscribe();
    http.expectOne(`${api}/auth/refresh`).flush(authResponse('b'));

    expect(service.token).toBe('b');
  });

  it('clears the session when the refresh is rejected', () => {
    service.login({ email: 'a', password: 'b' }).subscribe();
    http.expectOne(`${api}/auth/login`).flush(authResponse());

    service.refreshAccessToken().subscribe({ error: () => undefined });
    http.expectOne(`${api}/auth/refresh`).flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(service.isAuthenticated()).toBeFalse();
  });

  it('does not call the API on startup for visitors who never signed in', async () => {
    await service.restoreSession();

    http.expectNone(`${api}/auth/refresh`);
    expect(service.isAuthenticated()).toBeFalse();
  });

  it('restores the session from the refresh cookie after a reload', async () => {
    localStorage.setItem('taskflow.hasSession', '1');

    const restored = service.restoreSession();
    http.expectOne(`${api}/auth/refresh`).flush(authResponse('restored'));
    await restored;

    expect(service.token).toBe('restored');
  });

  it('revokes the server session on logout', () => {
    service.login({ email: 'a', password: 'b' }).subscribe();
    http.expectOne(`${api}/auth/login`).flush(authResponse());

    service.logout(false);

    const req = http.expectOne(`${api}/auth/logout`);
    expect(req.request.withCredentials).toBeTrue();
    req.flush(null);
    expect(service.isAuthenticated()).toBeFalse();
  });

  it('refreshes before handing out a token that is about to expire', async () => {
    service.login({ email: 'a', password: 'b' }).subscribe();
    http.expectOne(`${api}/auth/login`).flush(authResponse('old', 0));

    const token = service.getValidToken();
    http.expectOne(`${api}/auth/refresh`).flush(authResponse('fresh'));

    expect(await token).toBe('fresh');
  });
});
