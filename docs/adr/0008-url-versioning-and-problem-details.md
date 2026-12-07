# 0008. URL-segment API versioning and RFC 9457 ProblemDetails everywhere

- Status: Accepted

## Context

The API is about to change shape in a breaking way (`rowVersion` required on PUT, refresh cookies, paging).
Errors were produced by a custom middleware in an ad-hoc JSON shape that didn't carry anything a support engineer
could use to find the matching logs.

## Decision

- **Versioning** with `Asp.Versioning`: every controller is `[ApiVersion("1.0")]` under
  `api/v{version:apiVersion}/...`, and the API explorer substitutes the version into routes so Swagger shows
  `/api/v1/...`. Only a `v1` Swagger document exists today; a v2 would add a second one. The old unversioned
  routes are gone (404).
- **Errors** use RFC 9457 `application/problem+json` from a single `IExceptionHandler`:
  validation → 400 (with `errors` per field), unauthorized → 401, forbidden → 403, not found → 404,
  conflict and `DbUpdateConcurrencyException` → 409, client cancellation → 499 (not logged as an error),
  anything else → 500 with a generic message. Framework-generated errors (401 from JWT, 404 routes, 429 from the
  rate limiter) go through `UseStatusCodePages`, so they get the same shape.
- Every problem response includes **`traceId`** (W3C trace id, matching OpenTelemetry traces) and
  **`correlationId`** (the `X-Correlation-ID` echoed on every response and pushed into every log event).
- `CancellationToken`s flow from controllers to EF queries, so abandoned requests stop using the database.

## Consequences

- A user-reported error id leads directly to the logs and the trace.
- URL versioning is visible and cache-friendly, but a v2 means duplicating routes for changed controllers. This is
  accepted because breaking changes should be rare and explicit.
- The SPA's base URL now includes `/api/v1`, a one-line change per environment.

## Alternatives considered

- **Header or media-type versioning**: cleaner URLs, but harder to use from a browser, curl or Swagger, and easy
  to forget in proxies and caches.
- **No versioning, additive changes only**: fine until the first unavoidable breaking change, which is now.
- **Keeping the custom error middleware**: works, but duplicates what the framework provides and misses
  framework-generated errors.
