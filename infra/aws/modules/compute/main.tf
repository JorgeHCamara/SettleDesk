# The five Lambda functions (C# .NET on the dotnet10 runtime), their roles and log groups,
# the SQS event source mappings, the reconciliation state machine and its nightly schedule.
# Nothing here runs in a VPC and nothing is always on.

locals {
  functions = {
    api = {
      package = "api.zip"
      handler = "SettleDesk.Api"
      timeout = 30
    }
    migrate = {
      package = "api.zip"
      handler = "SettleDesk.Api"
      timeout = 300
    }
    extract = {
      package = "extract.zip"
      handler = "SettleDesk.Workers.Extract::SettleDesk.Workers.Extract.Function::HandleAsync"
      timeout = var.extract_timeout_seconds
    }
    match = {
      package = "match.zip"
      handler = "SettleDesk.Workers.Match::SettleDesk.Workers.Match.Function::HandleAsync"
      timeout = var.match_timeout_seconds
    }
    reconcile = {
      package = "reconcile.zip"
      handler = "SettleDesk.Workers.Reconcile::SettleDesk.Workers.Reconcile.Function::HandleAsync"
      timeout = 120
    }
  }

  function_names = { for key, _ in local.functions : key => "${var.name_prefix}-${key}" }
  workers        = { for key, value in local.functions : key => value if contains(["extract", "match", "reconcile"], key) }

  memory_mb = 1024

  # The account id, read from an ARN that Terraform already has. This avoids the
  # aws_caller_identity data source, which calls AWS and breaks the offline plan.
  account_id = split(":", aws_cloudwatch_log_group.lambda["api"].arn)[4]

  # Exact names: the double underscore is the .NET configuration separator.
  common_environment = {
    Aws__Region                    = var.aws_region
    Aws__DocumentsBucket           = var.documents_bucket.name
    Aws__LedgerTable               = var.ledger_table.name
    Aws__IdempotencyTable          = var.idempotency_table.name
    Aws__IngestQueueName           = var.ingest_queue.name
    Aws__MatchQueueName            = var.match_queue.name
    Aws__IngestDeadLetterQueueName = var.ingest_dlq.name
    Aws__MatchDeadLetterQueueName  = var.match_dlq.name
    Aws__ExtractFunctionName       = local.function_names["extract"]
    Aws__MatchFunctionName         = local.function_names["match"]
    Metrics__Provider              = "Emf"
    Lab__Enabled                   = "false"
    Pipeline__MaxReceiveCount      = tostring(var.max_receive_count)
    Secrets__SsmPrefix             = var.ssm_prefix
    Database__Provider             = "Postgres"
    Database__Dsql__Endpoint       = var.dsql_endpoint
  }

  extra_environment = {
    api = {
      ASPNETCORE_ENVIRONMENT = "Production"
    }
    migrate = {
      ASPNETCORE_ENVIRONMENT = "Production"
      SettleDesk__Mode       = "Migrate"
      Seed__Enabled          = "true"
    }
    extract = {
      Extraction__Provider = var.extraction_provider
      ANTHROPIC_MODEL      = "claude-haiku-5-5"
    }
    match     = {}
    reconcile = {}
  }

  dynamodb_read_actions = [
    "dynamodb:BatchGetItem",
    "dynamodb:GetItem",
    "dynamodb:Query",
    "dynamodb:Scan",
  ]
  dynamodb_write_actions = [
    "dynamodb:DeleteItem",
    "dynamodb:PutItem",
    "dynamodb:UpdateItem",
  ]
  pipeline_table_arns = [var.ledger_table.arn, var.idempotency_table.arn, var.events_table.arn]

  sqs_consume_actions = [
    "sqs:ChangeMessageVisibility",
    "sqs:DeleteMessage",
    "sqs:GetQueueAttributes",
    "sqs:ReceiveMessage",
  ]

  # Statements that several roles share.
  statement_secrets = {
    Sid      = "ReadSecretsUnderThePrefix"
    Effect   = "Allow"
    Action   = ["ssm:GetParameter", "ssm:GetParameters", "ssm:GetParametersByPath"]
    Resource = [var.ssm_path_arn, "${var.ssm_path_arn}/*"]
  }
  statement_database = {
    Sid      = "ConnectToTheDsqlCluster"
    Effect   = "Allow"
    Action   = ["dsql:DbConnectAdmin"]
    Resource = [var.dsql_cluster_arn]
  }
  statement_logs = {
    for key, _ in local.functions : key => {
      Sid      = "WriteOwnLogs"
      Effect   = "Allow"
      Action   = ["logs:CreateLogStream", "logs:PutLogEvents"]
      Resource = ["${aws_cloudwatch_log_group.lambda[key].arn}:*"]
    }
  }

  documents_prefix_arns = {
    incoming   = "${var.documents_bucket.arn}/incoming/*"
    processed  = "${var.documents_bucket.arn}/processed/*"
    quarantine = "${var.documents_bucket.arn}/quarantine/*"
  }
}

# ---------------------------------------------------------------------------
# Log groups and roles: one of each per function
# ---------------------------------------------------------------------------

resource "aws_cloudwatch_log_group" "lambda" {
  for_each = local.functions

  name              = "/aws/lambda/${local.function_names[each.key]}"
  retention_in_days = var.log_retention_days
}

resource "aws_iam_role" "lambda" {
  for_each = local.functions

  name = "${local.function_names[each.key]}-role"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Action    = "sts:AssumeRole"
      Principal = { Service = "lambda.amazonaws.com" }
    }]
  })
}

resource "aws_iam_role_policy" "api" {
  name = "access"
  role = aws_iam_role.lambda["api"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      local.statement_logs["api"],
      local.statement_secrets,
      local.statement_database,
      {
        Sid    = "ReadAndWriteDocuments"
        Effect = "Allow"
        Action = ["s3:GetObject", "s3:GetObjectTagging", "s3:PutObject", "s3:PutObjectTagging"]
        Resource = [
          local.documents_prefix_arns.incoming,
          local.documents_prefix_arns.processed,
          local.documents_prefix_arns.quarantine,
        ]
      },
      {
        Sid      = "MoveOutOfIncoming"
        Effect   = "Allow"
        Action   = ["s3:DeleteObject"]
        Resource = [local.documents_prefix_arns.incoming]
      },
      {
        Sid       = "ListDocumentPrefixes"
        Effect    = "Allow"
        Action    = ["s3:ListBucket"]
        Resource  = [var.documents_bucket.arn]
        Condition = { StringLike = { "s3:prefix" = ["incoming/*", "processed/*", "quarantine/*"] } }
      },
      {
        Sid      = "ReadAndWritePipelineTables"
        Effect   = "Allow"
        Action   = concat(local.dynamodb_read_actions, local.dynamodb_write_actions)
        Resource = local.pipeline_table_arns
      },
      {
        # The operator console reads queue depth and redrives dead letters.
        Sid      = "OperateTheQueues"
        Effect   = "Allow"
        Action   = concat(local.sqs_consume_actions, ["sqs:GetQueueUrl", "sqs:SendMessage"])
        Resource = [var.ingest_queue.arn, var.match_queue.arn, var.ingest_dlq.arn, var.match_dlq.arn]
      },
      {
        Sid      = "StartTheReconciliation"
        Effect   = "Allow"
        Action   = ["states:StartExecution"]
        Resource = [aws_sfn_state_machine.reconcile.arn]
      },
      {
        Sid      = "ReadReconciliationExecutions"
        Effect   = "Allow"
        Action   = ["states:DescribeExecution"]
        Resource = ["${replace(aws_sfn_state_machine.reconcile.arn, ":stateMachine:", ":execution:")}:*"]
      },
      {
        # The operator console shows whether the consumers are paused.
        # lambda:ListEventSourceMappings does not support resource-level permissions,
        # so the resource has to be "*". It only reads.
        Sid      = "ListConsumers"
        Effect   = "Allow"
        Action   = ["lambda:ListEventSourceMappings"]
        Resource = ["*"]
      },
      {
        # Pause and resume: only the two mappings of this stack.
        Sid      = "PauseAndResumeConsumers"
        Effect   = "Allow"
        Action   = ["lambda:GetEventSourceMapping", "lambda:UpdateEventSourceMapping"]
        Resource = [aws_lambda_event_source_mapping.extract.arn, aws_lambda_event_source_mapping.match.arn]
      },
    ]
  })
}

resource "aws_iam_role_policy" "migrate" {
  name = "access"
  role = aws_iam_role.lambda["migrate"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      local.statement_logs["migrate"],
      local.statement_secrets,
      local.statement_database,
    ]
  })
}

resource "aws_iam_role_policy" "extract" {
  name = "access"
  role = aws_iam_role.lambda["extract"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      local.statement_logs["extract"],
      local.statement_secrets,
      {
        Sid      = "ReadIncomingDocuments"
        Effect   = "Allow"
        Action   = ["s3:GetObject", "s3:GetObjectTagging"]
        Resource = [local.documents_prefix_arns.incoming]
      },
      {
        # A move is a copy followed by a delete of the source.
        Sid      = "MoveOutOfIncoming"
        Effect   = "Allow"
        Action   = ["s3:DeleteObject"]
        Resource = [local.documents_prefix_arns.incoming]
      },
      {
        Sid      = "WriteProcessedAndQuarantine"
        Effect   = "Allow"
        Action   = ["s3:PutObject", "s3:PutObjectTagging"]
        Resource = [local.documents_prefix_arns.processed, local.documents_prefix_arns.quarantine]
      },
      {
        Sid      = "ReadAndWritePipelineTables"
        Effect   = "Allow"
        Action   = concat(local.dynamodb_read_actions, local.dynamodb_write_actions)
        Resource = local.pipeline_table_arns
      },
      {
        Sid      = "ConsumeTheIngestQueue"
        Effect   = "Allow"
        Action   = local.sqs_consume_actions
        Resource = [var.ingest_queue.arn]
      },
      {
        Sid      = "SendToTheMatchQueue"
        Effect   = "Allow"
        Action   = ["sqs:GetQueueUrl", "sqs:SendMessage"]
        Resource = [var.match_queue.arn]
      },
    ]
  })
}

resource "aws_iam_role_policy" "match" {
  name = "access"
  role = aws_iam_role.lambda["match"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      local.statement_logs["match"],
      local.statement_secrets,
      local.statement_database,
      {
        Sid      = "ReadAndWritePipelineTables"
        Effect   = "Allow"
        Action   = concat(local.dynamodb_read_actions, local.dynamodb_write_actions)
        Resource = local.pipeline_table_arns
      },
      {
        Sid      = "ConsumeTheMatchQueue"
        Effect   = "Allow"
        Action   = local.sqs_consume_actions
        Resource = [var.match_queue.arn]
      },
    ]
  })
}

resource "aws_iam_role_policy" "reconcile" {
  name = "access"
  role = aws_iam_role.lambda["reconcile"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      local.statement_logs["reconcile"],
      local.statement_secrets,
      local.statement_database,
      {
        Sid      = "ReadTheLedger"
        Effect   = "Allow"
        Action   = local.dynamodb_read_actions
        Resource = [var.ledger_table.arn]
      },
    ]
  })
}

# ---------------------------------------------------------------------------
# Functions
# ---------------------------------------------------------------------------

# The workers do not depend on the state machine. The API does (it starts executions),
# and the state machine depends on the reconcile function, so the API is a separate
# resource. That keeps the dependency graph free of cycles.
resource "aws_lambda_function" "worker" {
  for_each = local.workers

  function_name    = local.function_names[each.key]
  role             = aws_iam_role.lambda[each.key].arn
  runtime          = "dotnet10"
  architectures    = ["x86_64"]
  handler          = each.value.handler
  filename         = "${var.lambda_package_dir}/${each.value.package}"
  source_code_hash = filebase64sha256("${var.lambda_package_dir}/${each.value.package}")
  memory_size      = local.memory_mb
  timeout          = each.value.timeout

  # -1 means "not reserved". See the variable description for new accounts.
  reserved_concurrent_executions = var.worker_reserved_concurrency

  environment {
    variables = merge(local.common_environment, local.extra_environment[each.key])
  }

  logging_config {
    log_format = "Text"
    log_group  = aws_cloudwatch_log_group.lambda[each.key].name
  }
}

resource "aws_lambda_function" "migrate" {
  function_name    = local.function_names["migrate"]
  role             = aws_iam_role.lambda["migrate"].arn
  runtime          = "dotnet10"
  architectures    = ["x86_64"]
  handler          = local.functions["migrate"].handler
  filename         = "${var.lambda_package_dir}/${local.functions["migrate"].package}"
  source_code_hash = filebase64sha256("${var.lambda_package_dir}/${local.functions["migrate"].package}")
  memory_size      = local.memory_mb
  timeout          = local.functions["migrate"].timeout

  environment {
    variables = merge(local.common_environment, local.extra_environment["migrate"])
  }

  logging_config {
    log_format = "Text"
    log_group  = aws_cloudwatch_log_group.lambda["migrate"].name
  }

  # The deploy workflow invokes this function right after apply. Its permissions
  # must exist by then.
  depends_on = [aws_iam_role_policy.migrate]
}

resource "aws_lambda_function" "api" {
  function_name    = local.function_names["api"]
  role             = aws_iam_role.lambda["api"].arn
  runtime          = "dotnet10"
  architectures    = ["x86_64"]
  handler          = local.functions["api"].handler
  filename         = "${var.lambda_package_dir}/${local.functions["api"].package}"
  source_code_hash = filebase64sha256("${var.lambda_package_dir}/${local.functions["api"].package}")
  memory_size      = local.memory_mb
  timeout          = local.functions["api"].timeout

  environment {
    variables = merge(local.common_environment, local.extra_environment["api"], {
      Reconciliation__StateMachineArn = aws_sfn_state_machine.reconcile.arn
    })
  }

  logging_config {
    log_format = "Text"
    log_group  = aws_cloudwatch_log_group.lambda["api"].name
  }
}

# Only CloudFront may call this URL: AWS_IAM plus the permissions in the edge module.
resource "aws_lambda_function_url" "api" {
  function_name      = aws_lambda_function.api.function_name
  authorization_type = "AWS_IAM"
  invoke_mode        = "BUFFERED"
}

# ---------------------------------------------------------------------------
# SQS event source mappings (partial batch responses)
# ---------------------------------------------------------------------------

resource "aws_lambda_event_source_mapping" "extract" {
  event_source_arn        = var.ingest_queue.arn
  function_name           = aws_lambda_function.worker["extract"].arn
  batch_size              = 5
  function_response_types = ["ReportBatchItemFailures"]

  scaling_config {
    maximum_concurrency = 2
  }

  # Lambda checks the role's SQS permissions when the mapping is created.
  depends_on = [aws_iam_role_policy.extract]
}

resource "aws_lambda_event_source_mapping" "match" {
  event_source_arn        = var.match_queue.arn
  function_name           = aws_lambda_function.worker["match"].arn
  batch_size              = 5
  function_response_types = ["ReportBatchItemFailures"]

  scaling_config {
    maximum_concurrency = 2
  }

  depends_on = [aws_iam_role_policy.match]
}

# ---------------------------------------------------------------------------
# Reconciliation: Step Functions state machine (STANDARD) and its nightly schedule
# ---------------------------------------------------------------------------

resource "aws_cloudwatch_log_group" "state_machine" {
  name              = "/aws/vendedlogs/states/${var.name_prefix}-reconcile"
  retention_in_days = var.log_retention_days
}

resource "aws_iam_role" "state_machine" {
  name = "${var.name_prefix}-reconcile-sfn-role"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Action    = "sts:AssumeRole"
      Principal = { Service = "states.amazonaws.com" }
      Condition = { StringEquals = { "aws:SourceAccount" = local.account_id } }
    }]
  })
}

resource "aws_iam_role_policy" "state_machine" {
  name = "access"
  role = aws_iam_role.state_machine.id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid      = "InvokeOnlyTheReconcileFunction"
        Effect   = "Allow"
        Action   = ["lambda:InvokeFunction"]
        Resource = [aws_lambda_function.worker["reconcile"].arn]
      },
      {
        # Step Functions sets up log delivery to CloudWatch Logs with these calls.
        # They do not support resource-level permissions, so the resource is "*":
        # https://docs.aws.amazon.com/step-functions/latest/dg/cw-logs.html
        Sid    = "DeliverExecutionLogs"
        Effect = "Allow"
        Action = [
          "logs:CreateLogDelivery",
          "logs:DeleteLogDelivery",
          "logs:DescribeLogGroups",
          "logs:DescribeResourcePolicies",
          "logs:GetLogDelivery",
          "logs:ListLogDeliveries",
          "logs:PutResourcePolicy",
          "logs:UpdateLogDelivery",
        ]
        Resource = ["*"]
      },
    ]
  })
}

resource "aws_sfn_state_machine" "reconcile" {
  name     = "${var.name_prefix}-reconcile"
  type     = "STANDARD"
  role_arn = aws_iam_role.state_machine.arn

  # The definition is shared with the local stack. Its only placeholder is the function ARN.
  definition = templatefile("${path.root}/../statemachine/reconcile.asl.json", {
    reconcile_function_arn = aws_lambda_function.worker["reconcile"].arn
  })

  logging_configuration {
    log_destination        = "${aws_cloudwatch_log_group.state_machine.arn}:*"
    include_execution_data = false
    level                  = "ERROR"
  }

  depends_on = [aws_iam_role_policy.state_machine]
}

resource "aws_iam_role" "scheduler" {
  name = "${var.name_prefix}-nightly-reconcile-role"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Action    = "sts:AssumeRole"
      Principal = { Service = "scheduler.amazonaws.com" }
      Condition = { StringEquals = { "aws:SourceAccount" = local.account_id } }
    }]
  })
}

resource "aws_iam_role_policy" "scheduler" {
  name = "access"
  role = aws_iam_role.scheduler.id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid      = "StartOnlyTheReconciliation"
      Effect   = "Allow"
      Action   = ["states:StartExecution"]
      Resource = [aws_sfn_state_machine.reconcile.arn]
    }]
  })
}

# Templated target: the target ARN is the state machine, and EventBridge Scheduler calls
# StartExecution on it. The input is the execution input.
# https://docs.aws.amazon.com/scheduler/latest/UserGuide/managing-targets-templated.html
resource "aws_scheduler_schedule" "nightly_reconcile" {
  name                         = "${var.name_prefix}-nightly-reconcile"
  description                  = "Starts the SettleDesk reconciliation once a day."
  schedule_expression          = var.reconcile_schedule
  schedule_expression_timezone = "UTC"

  flexible_time_window {
    mode = "OFF"
  }

  target {
    arn      = aws_sfn_state_machine.reconcile.arn
    role_arn = aws_iam_role.scheduler.arn
    input    = jsonencode({})

    retry_policy {
      maximum_event_age_in_seconds = 3600
      maximum_retry_attempts       = 2
    }
  }

  depends_on = [aws_iam_role_policy.scheduler]
}
