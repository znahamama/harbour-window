# 0008. /v1 endpoints: cursor key, reference data in the cache, health

- Status: accepted
- Date: 2026-12-09

## Context

Task 7 serves the six `/v1` endpoints from the in-memory cache only. Three details were not settled by the plan:

- `/observations` cursors are HMAC-signed "with a server key", but no key exists. CloudFront may cache an `/observations` page for up to a day (`max-age=86400` for settled ranges), `nextCursor` included, so a page cached before a deploy can hand out a cursor that the next task must still accept.
- `/v1/sources` needs source-level attribution and `/v1/variables` needs every canonical variable with a description, but the cache held only per-station copies, and `variables` had no description.
- `/health` was "process up"; the plan's task 8 wants it to mean "process up and cache warmed".

## Decision

- **Cursor key.** `Cursor:Key` (base64, 32+ bytes) if configured; otherwise derived with HKDF-SHA256 from the origin-verify secret the task already receives (info `harbour-window/v1/observations-cursor`). Every task derives the same key, so cursors survive deploys, and no new secret or SSM parameter is needed. Rotating the origin-verify secret invalidates outstanding cursors: clients get `400` and start again from page one. Without either value (local development) the key is random.
- **Cursor contents.** Station, variable, `from`, `to` and the last `observed_at`. A cursor used with a different station, variable or explicit range is `400`. If `from`/`to` are omitted on a follow-up request, they come from the cursor, so a client paging with the default "last 7 days" range is not broken by `now` moving between pages.
- **Reference data in the snapshot.** `CacheSnapshot.Reference` holds every source and canonical variable, loaded at warm-up with the stations (two small queries) or built from the compiled seed on a cold start. Migration `AddVariableDescription` adds the nullable `variables.description` column and fills it for the 14 seeded variables.
- **Health.** `/health` returns `200` once the cache has warmed and `503` before; `/v1` returns a `503` problem (`warming-up`) in the same window. The `--healthcheck` mode already treats any non-2xx as unhealthy, so the container becomes healthy (and Cloud Map registers it) only once it can answer.
- **`/v1/hello` is removed.** It was the week-1 spike's probe; the infra README's checks now use `/v1/sources`.
- **Problem types** are relative references, `/docs#v1/description/{invalid-parameter|invalid-range|invalid-cursor|unknown-station|warming-up}` (changed Dec 10 from placeholder `https://harbourwindow.example/problems/…` URIs). RFC 9457 allows relative `type` values and recommends the full path when they are used. Resolved against the request's URL they open the matching "Errors" heading in `/docs`, written in the OpenAPI description; the ids are Scalar's (`v1/description/{heading}`). No host is configured in the API: an absolute URI would need the CloudFront domain passed to the task, which Terraform cannot do without a cycle (the distribution depends on the API, which depends on the service). An integration test checks that every type has its heading; the smoke test checks, on the live site, that a real error's type opens it.
