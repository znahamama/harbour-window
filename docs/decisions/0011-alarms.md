# 0011: Alarms from log metric filters

**Status:** accepted, 2026-12-09; per-source alarms added 2026-12-24

## Context

Task 10 needs two alarms, "no successful ingestion in 60 minutes" and "ECS task restarted", emailed
to the budget address. The free tier allows 10 alarms and 10 custom metrics.

## Decision

- **Ingestion.** The worker logs a named event, `IngestionSucceeded` (EventId 2001), when at least one
  source answered and the write committed. A log metric filter on `$.EventId = 2001` counts it, and
  the alarm fires after twelve 5-minute periods without one, treating missing data as breaching.
  The worker could call `PutMetricData` instead, but that needs the AWS SDK, an IAM permission and a
  network call on every tick; the JSON log line is already shipped. The EventId is a constant in
  `IngestionEngine`, and a test pins when it is logged.
- **Restarts.** ECS does not publish a restart metric. An EventBridge rule sends the service's
  `STOPPED` task events to a log group, and a metric filter counts those whose `stopCode` is not
  `UserInitiated` and whose `stoppedReason` is not a deployment's "Scaling activity initiated by
  (deployment ...)". Crashes, failed health checks, failed starts and host retirements all count.
- **One source failing** (added Dec 24, pulled forward from Phase 2). On Dec 20 ECCC's API timed out for
  about 14 hours and nothing alarmed, because the buoys kept answering. The worker now logs
  `SourcePolled` (EventId 2002) once per source per tick, with the percentage of that source's stations
  whose poll ended in `source_error` or `parse_error`. One metric filter publishes it as
  `SourceFailedPercent`, with the source as a dimension, and two alarms
  (`harbour-window-source-failing-erddap` and `-eccc`) fire when its one-hour average is above 50%.
  - **Why the hourly average.** Replayed over the polls of the two weeks to Dec 25, it alarms about 30
    minutes into the Dec 20 outage, alarms twice that day, and never otherwise. Requiring four polls in a
    row above 50% would have alarmed five times that day, the first one three hours in.
  - **Why the worker computes the percentage.** The free tier counts alarm metrics, not alarms. A
    `failed / total` expression uses two per alarm; this uses one.
  - **Missing data keeps the current state.** A dead worker is the no-ingestion alarm's job.
- **Delivery.** One unencrypted SNS topic with an email subscription. CloudWatch cannot publish to a
  topic encrypted with the AWS-managed key, and the notifications carry no secrets. The address is a
  sensitive Terraform variable and stays out of the repository.

## Consequences

- Changing an EventId, the `Source` or `FailedPercent` names, or the deployment wording ECS uses breaks
  an alarm silently; the module and the constants point at each other, and the filter patterns were
  checked with `test-metric-filter`, against log lines from the running API.
- The account now has 9 of its 10 free alarm metrics in use, counting the other projects in it. One more
  fits.
- Above 50% means strictly more than half. Each source has two stations, so one station failing for good
  while the other works is exactly 50% and does not alarm; its freshness badge shows it instead.
- A deploy within the 60-minute window does not reset the ingestion alarm: a task that fails to
  start ingesting after a deploy is caught the same way.
