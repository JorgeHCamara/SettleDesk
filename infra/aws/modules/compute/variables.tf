variable "name_prefix" {
  type = string
}

variable "aws_region" {
  type = string
}

variable "lambda_package_dir" {
  type = string
}

variable "extraction_provider" {
  type = string
}

variable "worker_reserved_concurrency" {
  type = number
}

variable "log_retention_days" {
  type = number
}

variable "reconcile_schedule" {
  type = string
}

variable "extract_timeout_seconds" {
  type = number
}

variable "match_timeout_seconds" {
  type = number
}

variable "max_receive_count" {
  type = number
}

variable "documents_bucket" {
  type = object({ name = string, arn = string })
}

variable "ledger_table" {
  type = object({ name = string, arn = string })
}

variable "idempotency_table" {
  type = object({ name = string, arn = string })
}

variable "events_table" {
  type = object({ name = string, arn = string })
}

variable "ingest_queue" {
  type = object({ name = string, arn = string, url = string })
}

variable "match_queue" {
  type = object({ name = string, arn = string, url = string })
}

variable "ingest_dlq" {
  type = object({ name = string, arn = string, url = string })
}

variable "match_dlq" {
  type = object({ name = string, arn = string, url = string })
}

variable "ssm_prefix" {
  description = "Parameter path with a trailing slash, for example /settledesk/."
  type        = string
}

variable "ssm_path_arn" {
  description = "ARN of the parameter path without a trailing slash."
  type        = string
}

variable "dsql_cluster_arn" {
  type = string
}

variable "dsql_endpoint" {
  type = string
}
