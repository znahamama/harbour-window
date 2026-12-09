# 0007. Unwritten ingestion data is kept until a write succeeds

- Status: accepted
- Date: 2026-12-09

## Context

The plan says a failed write "is retried next cycle; the overlap window catches it up". The overlap window starts at `last_observation_at − 2 hours`, and the worker reads `last_observation_at` from the cache, which moves forward even when the write fails, because the cache is swapped before the write. An outage longer than about 2 hours would leave a gap in Postgres that no later fetch covers. Reading `last_observation_at` from Postgres instead would mean a database read every tick, and would not work at all after a cold start without Neon.

## Decision

- **Pending buffer.** `IngestionEngine` keeps every accepted reading and every `ingestion_runs` row that has not been committed, keyed by station, variable and time (newest batch wins). Each write sends all of it in one transaction and clears the buffer only on commit. A write that fails, or that is skipped because another task holds the advisory lock, leaves the buffer as it is.
- **Bounded.** Readings older than 31 days leave the buffer, as they leave the cache; at most 3,000 runs per station (31 days of 15-minute ticks) are kept. In Phase 1 a full month is about 36,000 values.
- **The overlap window stays.** It still exists to pick up late uploads and corrections at the source.
- **The write has its own timeout** (60 s, retries included) rather than the stopping token, so a write in progress at shutdown finishes inside ECS's 120 s `stopTimeout`.
- **Cold start without Neon** uses the compiled seed (`StationCatalog.FromSeed`), the same rows the migrations insert, and backfills 30 days for every station; that backfill waits in the buffer until Neon returns.

## Consequences

- Data fetched during an outage reaches Postgres on the first successful write, however long the outage was, while the task stays up. If the task restarts during an outage, the buffer is lost, and Postgres only catches up as far back as the overlap window reaches from the newest stored observation, as in the original plan.
- When two tasks overlap (during a deploy), the one that skipped the write keeps its data and writes it on its next tick. The upsert makes the duplicate rows a no-op.
