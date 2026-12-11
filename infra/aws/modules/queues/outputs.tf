output "ingest_queue" {
  value = { name = aws_sqs_queue.ingest.name, arn = aws_sqs_queue.ingest.arn, url = aws_sqs_queue.ingest.url }
}

output "ingest_dlq" {
  value = { name = aws_sqs_queue.ingest_dlq.name, arn = aws_sqs_queue.ingest_dlq.arn, url = aws_sqs_queue.ingest_dlq.url }
}

output "match_queue" {
  value = { name = aws_sqs_queue.match.name, arn = aws_sqs_queue.match.arn, url = aws_sqs_queue.match.url }
}

output "match_dlq" {
  value = { name = aws_sqs_queue.match_dlq.name, arn = aws_sqs_queue.match_dlq.arn, url = aws_sqs_queue.match_dlq.url }
}
