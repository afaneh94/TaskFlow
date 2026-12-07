import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from './auth.service';

/** Marks a request that has already been retried after a refresh, so a second 401 doesn't loop. */
const RETRIED_AFTER_REFRESH = new HttpContextToken<boolean>(() => false);

const AUTH_ENDPOINT = /\/auth\/(login|register|refresh|logout)$/;

function withToken(req: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> {
  return token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;
}

/**
 * Attaches the bearer token to API calls. On a 401 it transparently refreshes the access token once and replays the
 * request; requests that fail while a refresh is already running wait for that same refresh (AuthService shares it),
 * so N parallel 401s cause exactly one /auth/refresh. If the refresh itself fails the session is over.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith(environment.apiUrl)) return next(req);

  const auth = inject(AuthService);
  const router = inject(Router);

  return next(withToken(req, auth.token)).pipe(
    catchError((error: unknown) => {
      const canRefresh =
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        !AUTH_ENDPOINT.test(req.url) &&
        !req.context.get(RETRIED_AFTER_REFRESH);
      if (!canRefresh) return throwError(() => error);

      return auth.refreshAccessToken().pipe(
        catchError(() => {
          auth.endSession(true, router.url);
          return throwError(() => error);
        }),
        switchMap((token) => next(withToken(req.clone({ context: req.context.set(RETRIED_AFTER_REFRESH, true) }), token))),
      );
    }),
  );
};
