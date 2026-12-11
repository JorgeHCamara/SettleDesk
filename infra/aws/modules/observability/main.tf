# One SNS topic with an email subscription, and the CloudWatch alarms that feed it.
#
# Alarm count. CloudWatch gives 10 standard alarm metrics for free each month
# (https://aws.amazon.com/cloudwatch/pricing/). The default set below is 9:
#   2 dead-letter queue depth + 5 function errors + 1 state machine failures + 1 API 5xx.
# extra_alarms = true adds 5 more (2 queue age + 3 worker throttles) for 14 in total;
# the 4 above the free 10 are billed. See docs/cost.md.

locals {
  alarm_actions = [aws_sns_topic.alarms.arn]

  extra_queue_age = var.extra_alarms ? var.source_queue_names : {}
  extra_throttles = var.extra_alarms ? toset(var.worker_function_names) : toset([])
}

resource "aws_sns_topic" "alarms" {
  name = "${var.name_prefix}-alarms"
}

# The address has to confirm the subscription from the email AWS sends.
resource "aws_sns_topic_subscription" "email" {
  topic_arn = aws_sns_topic.alarms.arn
  protocol  = "email"
  endpoint  = var.email
}

resource "aws_cloudwatch_metric_alarm" "dlq_depth" {
  for_each = var.dead_letter_queue_names

  alarm_name          = "${var.name_prefix}-${each.key}-dlq-not-empty"
  alarm_description   = "Messages are waiting in ${each.value}. Runbook: docs/runbooks."
  namespace           = "AWS/SQS"
  metric_name         = "ApproximateNumberOfMessagesVisible"
  dimensions          = { QueueName = each.value }
  statistic           = "Maximum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 0
  treat_missing_data  = "notBreaching"
  alarm_actions       = local.alarm_actions
  ok_actions          = local.alarm_actions
}

resource "aws_cloudwatch_metric_alarm" "function_errors" {
  for_each = var.function_names

  alarm_name          = "${each.value}-errors"
  alarm_description   = "The function ${each.value} reported errors."
  namespace           = "AWS/Lambda"
  metric_name         = "Errors"
  dimensions          = { FunctionName = each.value }
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 0
  treat_missing_data  = "notBreaching"
  alarm_actions       = local.alarm_actions
  ok_actions          = local.alarm_actions
}

resource "aws_cloudwatch_metric_alarm" "reconciliation_failed" {
  alarm_name          = "${var.name_prefix}-reconcile-executions-failed"
  alarm_description   = "A reconciliation execution failed."
  namespace           = "AWS/States"
  metric_name         = "ExecutionsFailed"
  dimensions          = { StateMachineArn = var.state_machine_arn }
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 0
  treat_missing_data  = "notBreaching"
  alarm_actions       = local.alarm_actions
  ok_actions          = local.alarm_actions
}

resource "aws_cloudwatch_metric_alarm" "api_5xx" {
  alarm_name          = "${var.api_function_name}-url-5xx"
  alarm_description   = "The API function URL answered with a 5xx status."
  namespace           = "AWS/Lambda"
  metric_name         = "Url5xxCount"
  dimensions          = { FunctionName = var.api_function_name }
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 0
  treat_missing_data  = "notBreaching"
  alarm_actions       = local.alarm_actions
  ok_actions          = local.alarm_actions
}

# --- Optional (extra_alarms = true) -------------------------------------------------

resource "aws_cloudwatch_metric_alarm" "queue_age" {
  for_each = local.extra_queue_age

  alarm_name          = "${var.name_prefix}-${each.key}-queue-oldest-message"
  alarm_description   = "The oldest message in ${each.value} is older than 5 minutes."
  namespace           = "AWS/SQS"
  metric_name         = "ApproximateAgeOfOldestMessage"
  dimensions          = { QueueName = each.value }
  statistic           = "Maximum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 300
  treat_missing_data  = "notBreaching"
  alarm_actions       = local.alarm_actions
  ok_actions          = local.alarm_actions
}

resource "aws_cloudwatch_metric_alarm" "worker_throttles" {
  for_each = local.extra_throttles

  alarm_name          = "${each.value}-throttles"
  alarm_description   = "The function ${each.value} was throttled."
  namespace           = "AWS/Lambda"
  metric_name         = "Throttles"
  dimensions          = { FunctionName = each.value }
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 0
  treat_missing_data  = "notBreaching"
  alarm_actions       = local.alarm_actions
  ok_actions          = local.alarm_actions
}
