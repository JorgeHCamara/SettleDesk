# SettleDesk in AWS: CloudFront + S3 + Lambda (function URL), SQS, DynamoDB, Aurora DSQL,
# Step Functions and EventBridge Scheduler in one Region. No VPC, no load balancer,
# no NAT gateway, no instances. Read README.md before you plan or apply.

locals {
  # Both consumers have the same timeout. The queue visibility timeouts follow from it.
  extract_timeout_seconds = 30
  match_timeout_seconds   = 30
  max_receive_count       = 3

  ssm_prefix = "/${var.name_prefix}/"

  # Bump to write new random values into the two SSM parameters (rotation).
  secrets_version = 1
}

# Bucket names are global. There is no account id in an offline plan, so a random
# suffix makes them unique.
resource "random_id" "suffix" {
  byte_length = 4
}

module "storage" {
  source = "./modules/storage"

  name_prefix = var.name_prefix
  suffix      = random_id.suffix.hex
}

module "queues" {
  source = "./modules/queues"

  name_prefix             = var.name_prefix
  extract_timeout_seconds = local.extract_timeout_seconds
  match_timeout_seconds   = local.match_timeout_seconds
  max_receive_count       = local.max_receive_count
}

module "data" {
  source = "./modules/data"

  name_prefix         = var.name_prefix
  aws_region          = var.aws_region
  deletion_protection = var.dsql_deletion_protection
}

# ---------------------------------------------------------------------------
# Secrets: generated here, stored only in SSM Parameter Store
# ---------------------------------------------------------------------------
# The values are ephemeral: Terraform makes them during apply, sends them to SSM through
# the write-only argument value_wo, and never writes them to the plan or the state.
# A new value is only sent when value_wo_version changes.
# SecureString uses the AWS managed key alias/aws/ssm (free). No customer KMS key.

ephemeral "random_password" "jwt_signing_key" {
  length  = 64
  special = false
}

ephemeral "random_password" "seed_user_password" {
  length           = 24
  min_lower        = 2
  min_upper        = 2
  min_numeric      = 2
  min_special      = 2
  override_special = "-_.!"
}

resource "aws_ssm_parameter" "jwt_signing_key" {
  name             = "${local.ssm_prefix}jwt-signing-key"
  description      = "Key that signs the SettleDesk API tokens."
  type             = "SecureString"
  value_wo         = ephemeral.random_password.jwt_signing_key.result
  value_wo_version = local.secrets_version
}

resource "aws_ssm_parameter" "seed_user_password" {
  name             = "${local.ssm_prefix}seed-user-password"
  description      = "Password of the seeded demo users."
  type             = "SecureString"
  value_wo         = ephemeral.random_password.seed_user_password.result
  value_wo_version = local.secrets_version
}

# ---------------------------------------------------------------------------
# S3 -> SQS: every object created under incoming/ becomes a message on the ingest queue
# ---------------------------------------------------------------------------
# Wired here, not in a module, so storage and queues do not depend on each other.

resource "aws_sqs_queue_policy" "ingest_from_documents_bucket" {
  queue_url = module.queues.ingest_queue.url

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid       = "AllowTheDocumentsBucketToSend"
      Effect    = "Allow"
      Principal = { Service = "s3.amazonaws.com" }
      Action    = "sqs:SendMessage"
      Resource  = module.queues.ingest_queue.arn
      Condition = { ArnEquals = { "aws:SourceArn" = module.storage.documents_bucket_arn } }
    }]
  })
}

resource "aws_s3_bucket_notification" "documents" {
  bucket = module.storage.documents_bucket_name

  queue {
    id            = "incoming-to-ingest-queue"
    queue_arn     = module.queues.ingest_queue.arn
    events        = ["s3:ObjectCreated:*"]
    filter_prefix = "incoming/"
  }

  # S3 checks that it may send to the queue when the notification is saved.
  depends_on = [aws_sqs_queue_policy.ingest_from_documents_bucket]
}

module "compute" {
  source = "./modules/compute"

  name_prefix                 = var.name_prefix
  aws_region                  = var.aws_region
  lambda_package_dir          = var.lambda_package_dir
  extraction_provider         = var.extraction_provider
  worker_reserved_concurrency = var.worker_reserved_concurrency
  log_retention_days          = var.log_retention_days
  reconcile_schedule          = var.reconcile_schedule
  extract_timeout_seconds     = local.extract_timeout_seconds
  match_timeout_seconds       = local.match_timeout_seconds
  max_receive_count           = local.max_receive_count

  documents_bucket  = { name = module.storage.documents_bucket_name, arn = module.storage.documents_bucket_arn }
  ledger_table      = module.data.ledger_table
  idempotency_table = module.data.idempotency_table
  events_table      = module.data.events_table
  ingest_queue      = module.queues.ingest_queue
  match_queue       = module.queues.match_queue
  ingest_dlq        = module.queues.ingest_dlq
  match_dlq         = module.queues.match_dlq

  ssm_prefix = local.ssm_prefix
  # ".../parameter/<prefix>", taken from a parameter ARN so that no account id is needed.
  ssm_path_arn = trimsuffix(aws_ssm_parameter.jwt_signing_key.arn, "/jwt-signing-key")

  dsql_cluster_arn = module.data.dsql_cluster_arn
  dsql_endpoint    = module.data.dsql_endpoint
}

module "edge" {
  source = "./modules/edge"

  name_prefix                     = var.name_prefix
  web_bucket_name                 = module.storage.web_bucket_name
  web_bucket_arn                  = module.storage.web_bucket_arn
  web_bucket_regional_domain_name = module.storage.web_bucket_regional_domain_name
  api_function_name               = module.compute.api_function_name
  api_function_url                = module.compute.api_function_url
}

module "observability" {
  source = "./modules/observability"

  name_prefix  = var.name_prefix
  email        = var.budget_email
  extra_alarms = var.extra_alarms

  dead_letter_queue_names = {
    ingest = module.queues.ingest_dlq.name
    match  = module.queues.match_dlq.name
  }
  source_queue_names = {
    ingest = module.queues.ingest_queue.name
    match  = module.queues.match_queue.name
  }
  function_names        = module.compute.function_names
  worker_function_names = module.compute.worker_function_names
  api_function_name     = module.compute.api_function_name
  state_machine_arn     = module.compute.state_machine_arn
}

module "budget" {
  source = "./modules/budget"

  name_prefix = var.name_prefix
  email       = var.budget_email
  limit_usd   = var.budget_limit_usd
}
