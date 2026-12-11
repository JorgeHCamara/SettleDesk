variable "name_prefix" {
  description = "Prefix of every resource name."
  type        = string
  default     = "settledesk"

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{2,20}$", var.name_prefix))
    error_message = "name_prefix must be 3 to 21 characters: lower-case letters, digits and hyphens, starting with a letter."
  }
}

variable "aws_region" {
  description = "AWS Region of the deployment."
  type        = string
  default     = "ca-central-1"
}

variable "budget_email" {
  description = "Email address that receives the budget notifications and the alarm emails. No default: the owner must choose it."
  type        = string

  validation {
    condition     = can(regex("^[^@\\s]+@[^@\\s]+$", var.budget_email))
    error_message = "budget_email must be an email address."
  }
}

variable "budget_limit_usd" {
  description = "Monthly cost budget in USD."
  type        = number
  default     = 5
}

variable "lambda_package_dir" {
  description = "Directory with api.zip, extract.zip, match.zip and reconcile.zip (built by CI). Relative paths start at infra/aws."
  type        = string
  default     = "../../artifacts/lambda"
}

variable "extraction_provider" {
  description = "Extraction:Provider of the extract function: Deterministic (offline) or Claude."
  type        = string
  default     = "Deterministic"

  validation {
    condition     = contains(["Deterministic", "Claude"], var.extraction_provider)
    error_message = "extraction_provider must be Deterministic or Claude."
  }
}

variable "worker_reserved_concurrency" {
  description = "Reserved concurrency of the extract, match and reconcile functions. -1 means do not reserve. A new AWS account with a low concurrency quota cannot reserve concurrency (Lambda keeps 100 unreserved): use -1 there."
  type        = number
  default     = 2

  validation {
    condition     = var.worker_reserved_concurrency == -1 || var.worker_reserved_concurrency >= 2
    error_message = "worker_reserved_concurrency must be -1 or at least 2 (the SQS event source mappings scale to 2)."
  }
}

variable "log_retention_days" {
  description = "Retention of every CloudWatch log group."
  type        = number
  default     = 7
}

variable "reconcile_schedule" {
  description = "EventBridge Scheduler expression of the nightly reconciliation, in UTC."
  type        = string
  default     = "cron(0 6 * * ? *)"
}

variable "dsql_deletion_protection" {
  description = "Deletion protection of the Aurora DSQL cluster. false lets scripts/teardown-aws.sh remove it."
  type        = bool
  default     = false
}

variable "extra_alarms" {
  description = "Adds the queue age and worker throttle alarms (5 more). Off by default so the total stays inside the 10 free alarm metrics. See docs/cost.md."
  type        = bool
  default     = false
}

variable "offline_plan" {
  description = "true = plan without AWS credentials (CI). Never apply with it."
  type        = bool
  default     = false
}
