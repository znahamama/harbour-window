# 0011: Alarms from log metric filters

**Status:** accepted, 2026-12-09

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
- **Delivery.** One unencrypted SNS topic with an email subscription. CloudWatch cannot publish to a
  topic encrypted with the AWS-managed key, and the notifications carry no secrets. The address is a
  sensitive Terraform variable and stays out of the repository.

## Consequences

- Changing the EventId or the deployment wording ECS uses breaks an alarm silently; the module and
  the constant point at each other, and the filter patterns were checked with `test-metric-filter`.
- A deploy within the 60-minute window does not reset the ingestion alarm: a task that fails to
  start ingesting after a deploy is caught the same way.
