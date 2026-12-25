output "alarm_topic_arn" {
  value = aws_sns_topic.alarms.arn
}

output "alarm_names" {
  value = concat(
    [aws_cloudwatch_metric_alarm.no_ingestion.alarm_name, aws_cloudwatch_metric_alarm.task_restarted.alarm_name],
    [for alarm in aws_cloudwatch_metric_alarm.source_failing : alarm.alarm_name],
  )
}

output "ecs_events_log_group" {
  value = aws_cloudwatch_log_group.ecs_events.name
}
