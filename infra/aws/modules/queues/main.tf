# Two work queues, each with a dead-letter queue. A message moves to the dead-letter
# queue after three receives. Same shape as infra/local/bootstrap/bootstrap.sh.

locals {
  # SQS guidance for Lambda: at least six times the function timeout. Plus 5 s of slack.
  ingest_visibility_timeout = var.extract_timeout_seconds * 6 + 5
  match_visibility_timeout  = var.match_timeout_seconds * 6 + 5
  dlq_retention_seconds     = 14 * 24 * 60 * 60
}

resource "aws_sqs_queue" "ingest_dlq" {
  name                      = "${var.name_prefix}-ingest-dlq"
  message_retention_seconds = local.dlq_retention_seconds
  sqs_managed_sse_enabled   = true
}

resource "aws_sqs_queue" "ingest" {
  name                       = "${var.name_prefix}-ingest-queue"
  visibility_timeout_seconds = local.ingest_visibility_timeout
  sqs_managed_sse_enabled    = true

  redrive_policy = jsonencode({
    deadLetterTargetArn = aws_sqs_queue.ingest_dlq.arn
    maxReceiveCount     = var.max_receive_count
  })
}

resource "aws_sqs_queue_redrive_allow_policy" "ingest_dlq" {
  queue_url = aws_sqs_queue.ingest_dlq.id

  redrive_allow_policy = jsonencode({
    redrivePermission = "byQueue"
    sourceQueueArns   = [aws_sqs_queue.ingest.arn]
  })
}

resource "aws_sqs_queue" "match_dlq" {
  name                      = "${var.name_prefix}-match-dlq"
  message_retention_seconds = local.dlq_retention_seconds
  sqs_managed_sse_enabled   = true
}

resource "aws_sqs_queue" "match" {
  name                       = "${var.name_prefix}-match-queue"
  visibility_timeout_seconds = local.match_visibility_timeout
  sqs_managed_sse_enabled    = true

  redrive_policy = jsonencode({
    deadLetterTargetArn = aws_sqs_queue.match_dlq.arn
    maxReceiveCount     = var.max_receive_count
  })
}

resource "aws_sqs_queue_redrive_allow_policy" "match_dlq" {
  queue_url = aws_sqs_queue.match_dlq.id

  redrive_allow_policy = jsonencode({
    redrivePermission = "byQueue"
    sourceQueueArns   = [aws_sqs_queue.match.arn]
  })
}
