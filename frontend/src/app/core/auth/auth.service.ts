import { computed, inject, Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { catchError, finalize, firstValueFrom, map, Observable, of, shareReplay, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthResponse, LoginRequest, RegisterRequest, User } from '../models/auth.models';

/** Non-secret hint that a refresh cookie probably exists, so first-time visitors don't trigger a pointless 401. */
const SESSION_HINT_KEY = 'taskflow.hasSession';
/** Refresh a little before expiry so a request never leaves with a token that dies in flight. */
const EXPIRY_SKEW_MS = 30_000;

interface Session {
  token: string;
  expiresAt: number;
  user: User;
}

/**
 * Session state. The access token lives only in memory (never in localStorage, where any XSS could read it);
 * the refresh token is an HttpOnly cookie the browser sends to /auth endpoints only. A page reload restores the
 * session by calling /auth/refresh from an app initializer.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly baseUrl = `${environment.apiUrl}/auth`;

  private readonly session = signal<Session | null>(null);
  private refreshInFlight$: Observable<string> | null = null;

  readonly currentUser = computed(() => this.session()?.user ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);

  get token(): string | null {
    return this.session()?.token ?? null;
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${this.baseUrl}/login`, request, { withCredentials: true })
      .pipe(tap((r) => this.storeSession(r)));
  }

  register(request: RegisterRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${this.baseUrl}/register`, request, { withCredentials: true })
      .pipe(tap((r) => this.storeSession(r)));
  }

  /**
   * Exchanges the refresh cookie for a new access token. Concurrent callers share one request: the server rotates
   * the refresh token on every use, so two parallel refreshes would look like token reuse and end the session.
   */
  refreshAccessToken(): Observable<string> {
    this.refreshInFlight$ ??= this.http.post<AuthResponse>(`${this.baseUrl}/refresh`, null, { withCredentials: true }).pipe(
      tap((r) => this.storeSession(r)),
      map((r) => r.accessToken),
      catchError((error: unknown) => {
        this.clearSession();
        throw error;
      }),
      finalize(() => (this.refreshInFlight$ = null)),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
    return this.refreshInFlight$;
  }

  /** Used by the SignalR client, which can't go through the HTTP interceptor. */
  async getValidToken(): Promise<string | null> {
    const session = this.session();
    if (!session) return null;
    if (session.expiresAt - Date.now() > EXPIRY_SKEW_MS) return session.token;
    return firstValueFrom(this.refreshAccessToken().pipe(catchError(() => of(null))));
  }

  /** App initializer: silently restore the session after a reload. Never rejects. */
  restoreSession(): Promise<void> {
    if (localStorage.getItem(SESSION_HINT_KEY) !== '1') return Promise.resolve();
    return firstValueFrom(this.refreshAccessToken().pipe(map(() => undefined), catchError(() => of(undefined))));
  }

  /** Revokes the server-side session (best effort) and forgets the local one. */
  logout(redirect = true): void {
    this.http
      .post<void>(`${this.baseUrl}/logout`, null, { withCredentials: true })
      .pipe(catchError(() => of(undefined)))
      .subscribe();
    this.endSession(redirect);
  }

  /** Local sign-out after the session is known to be dead (e.g. refresh rejected). */
  endSession(redirect = true, returnUrl?: string): void {
    this.clearSession();
    if (redirect) {
      void this.router.navigate(['/login'], returnUrl ? { queryParams: { returnUrl } } : undefined);
    }
  }

  private storeSession(response: AuthResponse): void {
    localStorage.setItem(SESSION_HINT_KEY, '1');
    this.session.set({
      token: response.accessToken,
      expiresAt: new Date(response.expiresAtUtc).getTime(),
      user: response.user,
    });
  }

  private clearSession(): void {
    localStorage.removeItem(SESSION_HINT_KEY);
    this.session.set(null);
  }
}
