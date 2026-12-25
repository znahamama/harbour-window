# Alarms, emailed to the budget address through SNS:
#   - no successful ingestion in 60 minutes
#   - one source (ERDDAP or ECCC) failing more than half its polls over an hour
#   - the API's ECS task stopped for a reason other than a deployment or a manual stop
#
# Four alarms on four custom metrics. CloudWatch's free tier is 10 alarm metrics and 10 custom metrics
# for the whole account, which other projects share: count theirs before adding more.

data "aws_caller_identity" "current" {}
data "aws_region" "current" {}

locals {
  namespace = "HarbourWindow"
}

# ---------------------------------------------------------------------------
# SNS
# ---------------------------------------------------------------------------

# Unencrypted on purpose: CloudWatch alarms cannot publish to a topic encrypted with the AWS-managed
# SNS key, and alarm notifications carry no secrets.
resource "aws_sns_topic" "alarms" {
  name = "${var.name}-alarms"
}

# AWS emails a confirmation link; nothing is delivered until it is clicked.
resource "aws_sns_topic_subscription" "email" {
  topic_arn = aws_sns_topic.alarms.arn
  protocol  = "email"
  endpoint  = var.alarm_email
}

# ---------------------------------------------------------------------------
# No successful ingestion in 60 minutes
# ---------------------------------------------------------------------------

# The worker logs EventId 2001 (IngestionEngine.IngestionSucceededEventId) when at least one source
# answered and the tick's write committed. A tick runs every 15 minutes.
resource "aws_cloudwatch_log_metric_filter" "ingestion_succeeded" {
  name           = "${var.name}-ingestion-succeeded"
  log_group_name = var.api_log_group_name
  pattern        = "{ $.EventId = 2001 }"

  metric_transformation {
    namespace = local.namespace
    name      = "IngestionSucceeded"
    value     = "1"
    unit      = "Count"
  }
}

# Twelve 5-minute periods with no success = 60 minutes. Missing data counts as breaching, so a dead
# task (no logs at all) alarms as surely as a worker whose ticks keep failing.
resource "aws_cloudwatch_metric_alarm" "no_ingestion" {
  alarm_name          = "${var.name}-no-ingestion-60m"
  alarm_description   = "No successful ingestion in 60 minutes: no source answered, or nothing reached the database. Check the /harbour-window/api logs for the latest \"Ingestion tick\" lines."
  namespace           = local.namespace
  metric_name         = aws_cloudwatch_log_metric_filter.ingestion_succeeded.metric_transformation[0].name
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 12
  datapoints_to_alarm = 12
  comparison_operator = "LessThanThreshold"
  threshold           = 1
  treat_missing_data  = "breaching"
  alarm_actions       = [aws_sns_topic.alarms.arn]
  ok_actions          = [aws_sns_topic.alarms.arn]
}

# ---------------------------------------------------------------------------
# One source failing more than half its polls over an hour
# ---------------------------------------------------------------------------

# The worker logs EventId 2002 (IngestionEngine.SourcePolledEventId) once per source per tick, with the
# percentage of that source's stations whose poll failed. The percentage is computed in the worker, so
# each alarm needs one metric; a failed / total expression would use two of the free ones.
resource "aws_cloudwatch_log_metric_filter" "source_polled" {
  name           = "${var.name}-source-polled"
  log_group_name = var.api_log_group_name
  pattern        = "{ ($.EventId = 2002) && ($.State.Source = \"*\") && ($.State.FailedPercent >= 0) }"

  metric_transformation {
    namespace = local.namespace
    name      = "SourceFailedPercent"
    value     = "$.State.FailedPercent"
    unit      = "Percent"
    dimensions = {
      Source = "$.State.Source"
    }
  }
}

# The mean of the last hour's four polls, re-evaluated every minute (CloudWatch's default sliding window).
# Missing data keeps the current state: a dead worker is the no-ingestion alarm's job, and it must not
# make this one say "OK".
resource "aws_cloudwatch_metric_alarm" "source_failing" {
  for_each = var.source_codes

  alarm_name          = "${var.name}-source-failing-${each.key}"
  alarm_description   = "More than half of the polls of ${each.value} failed over the last hour. The site keeps serving that source's older readings, and the worker catches up by itself when the source returns. Reasons are in ingestion_runs.error and the /harbour-window/api logs."
  namespace           = local.namespace
  metric_name         = aws_cloudwatch_log_metric_filter.source_polled.metric_transformation[0].name
  dimensions          = { Source = each.value }
  statistic           = "Average"
  period              = 3600
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 50
  treat_missing_data  = "ignore"
  alarm_actions       = [aws_sns_topic.alarms.arn]
  ok_actions          = [aws_sns_topic.alarms.arn]
}

# ---------------------------------------------------------------------------
# ECS task restarted
# ---------------------------------------------------------------------------

# Every STOPPED event for the API service lands here, deployments included, so the reason for any
# restart can be read later.
resource "aws_cloudwatch_log_group" "ecs_events" {
  name              = "/aws/events/${var.name}-ecs-tasks"
  retention_in_days = 14
}

resource "aws_cloudwatch_event_rule" "task_stopped" {
  name        = "${var.name}-task-stopped"
  description = "Harbour Window API tasks that stopped (any reason)"
  event_pattern = jsonencode({
    source      = ["aws.ecs"]
    detail-type = ["ECS Task State Change"]
    detail = {
      clusterArn = ["arn:aws:ecs:${data.aws_region.current.region}:${data.aws_caller_identity.current.account_id}:cluster/${var.cluster_name}"]
      group      = ["service:${var.service_name}"]
      lastStatus = ["STOPPED"]
    }
  })
}

resource "aws_cloudwatch_event_target" "task_stopped" {
  rule = aws_cloudwatch_event_rule.task_stopped.name
  arn  = aws_cloudwatch_log_group.ecs_events.arn
}

data "aws_iam_policy_document" "ecs_events_delivery" {
  statement {
    actions   = ["logs:CreateLogStream"]
    resources = ["${aws_cloudwatch_log_group.ecs_events.arn}:*"]
    principals {
      type        = "Service"
      identifiers = ["events.amazonaws.com", "delivery.logs.amazonaws.com"]
    }
  }

  statement {
    actions   = ["logs:PutLogEvents"]
    resources = ["${aws_cloudwatch_log_group.ecs_events.arn}:*:*"]
    principals {
      type        = "Service"
      identifiers = ["events.amazonaws.com", "delivery.logs.amazonaws.com"]
    }
    condition {
      test     = "ArnEquals"
      variable = "aws:SourceArn"
      values   = [aws_cloudwatch_event_rule.task_stopped.arn]
    }
  }
}

resource "aws_cloudwatch_log_resource_policy" "ecs_events_delivery" {
  policy_name     = "${var.name}-ecs-events-delivery"
  policy_document = data.aws_iam_policy_document.ecs_events_delivery.json
}

# A restart is any stop except a rolling deployment replacing the task ("Scaling activity initiated
# by (deployment ecs-svc/...)") or someone stopping it by hand (UserInitiated): a crash, a failed
# container health check, a task that failed to start, or Fargate retiring the host.
resource "aws_cloudwatch_log_metric_filter" "task_restarted" {
  name           = "${var.name}-task-restarted"
  log_group_name = aws_cloudwatch_log_group.ecs_events.name
  pattern        = "{ ($.detail.lastStatus = \"STOPPED\") && ($.detail.stopCode != \"UserInitiated\") && ($.detail.stoppedReason != \"Scaling activity initiated by (deployment*\") }"

  metric_transformation {
    namespace = local.namespace
    name      = "TaskRestarted"
    value     = "1"
    unit      = "Count"
  }
}

resource "aws_cloudwatch_metric_alarm" "task_restarted" {
  alarm_name          = "${var.name}-task-restarted"
  alarm_description   = "The API's ECS task stopped outside a deployment (crash, failed health check, failed start or host retirement). The reason is in /aws/events/${var.name}-ecs-tasks."
  namespace           = local.namespace
  metric_name         = aws_cloudwatch_log_metric_filter.task_restarted.metric_transformation[0].name
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanOrEqualToThreshold"
  threshold           = 1
  treat_missing_data  = "notBreaching"
  alarm_actions       = [aws_sns_topic.alarms.arn]
  ok_actions          = [aws_sns_topic.alarms.arn]
}
