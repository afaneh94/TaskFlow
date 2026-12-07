# 0002. Short-lived access tokens in memory, rotating refresh tokens in an HttpOnly cookie

- Status: Accepted

## Context

The original app issued a single long-lived JWT and stored it in `localStorage`. Any XSS could read it, and a
stolen token stayed valid until it expired, with no way to revoke it or log out server-side.

## Decision

- **Access token**: JWT, 15 minutes, returned in the response body and kept **only in memory** in the SPA.
- **Refresh token**: 32 random bytes, sent as cookie `taskflow_refresh` with `HttpOnly; Secure; SameSite=Strict;
  Path=/api/v1/auth`, 7-day lifetime. Only a **SHA-256 hash** is stored (`RefreshTokens` table).
- **Rotation**: every `/auth/refresh` revokes the presented token and issues a new one in the same *family*.
- **Reuse detection**: presenting an already-revoked token revokes the whole family (every session descended from
  that login), logs a warning and increments the `taskflow.auth.refresh_token_reuse` counter. A stolen token
  is therefore usable at most until the legitimate client refreshes, and then kills the thief's session as well.
- **Race safety**: `RevokedAtUtc` is an EF concurrency token, so two simultaneous refreshes of the same token can't
  both succeed. The SPA shares one in-flight refresh between all callers (interceptor and SignalR), so it never
  races itself.
- **Logout** revokes the token server-side and deletes the cookie.
- **Page reload**: an app initializer calls `/auth/refresh`. A non-secret `localStorage` flag avoids a pointless
  401 for visitors who never signed in.

## Consequences

- An XSS payload can still *use* the session while the page is open, but can't exfiltrate a long-lived credential.
- `SameSite=Strict` + same-origin deployment (nginx proxies `/api`) means no CSRF token is needed for the cookie
  endpoints. In development the SPA (4201) and API (5101) are both `localhost`, which browsers treat as same-site.
- **Two tabs** refreshing at the same moment can look like reuse, because the in-flight refresh isn't shared
  across tabs, and both get signed out. That's rare with 15-minute tokens. A `BroadcastChannel` lock would fix it.
- Not yet built: a cleanup job for expired/revoked token rows, and an absolute family lifetime (today a family can
  be extended indefinitely by refreshing within 7 days).

## Alternatives considered

- **Token in `localStorage`** (status quo): simplest, but the token can be read by any XSS.
- **Pure cookie session (BFF pattern)**: strongest option for browsers, but requires a server-side session store
  and makes the API less convenient for non-browser clients.
- **Opaque tokens + introspection**: needs a DB hit per request; JWT validation is local and fast.
