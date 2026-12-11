# One-time bootstrap for the deploy workflow:
#   1. the GitHub Actions OIDC provider,
#   2. the deploy role, which only the production environment of one repository can assume,
#   3. the S3 bucket that holds the Terraform state of infra/aws for that workflow.
# No access keys are created anywhere.

data "aws_caller_identity" "current" {}

locals {
  account_id   = data.aws_caller_identity.current.account_id
  oidc_host    = "token.actions.githubusercontent.com"
  provider_arn = "arn:aws:iam::${local.account_id}:oidc-provider/${local.oidc_host}"
  prefix       = var.name_prefix
  region       = var.aws_region
  state_key    = "${local.prefix}/terraform.tfstate"
}

# AWS checks GitHub's certificate against its own trusted root CAs, so no thumbprint
# list is needed.
resource "aws_iam_openid_connect_provider" "github" {
  count = var.create_oidc_provider ? 1 : 0

  url            = "https://${local.oidc_host}"
  client_id_list = ["sts.amazonaws.com"]
}

resource "aws_iam_role" "deploy" {
  name                 = "${local.prefix}-github-deploy"
  description          = "Assumed by GitHub Actions (${var.github_repository}, environment ${var.github_environment}) to deploy SettleDesk."
  max_session_duration = 3600

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Action    = "sts:AssumeRoleWithWebIdentity"
      Principal = { Federated = local.provider_arn }
      Condition = {
        StringEquals = {
          "${local.oidc_host}:aud" = "sts.amazonaws.com"
          "${local.oidc_host}:sub" = "repo:${var.github_repository}:environment:${var.github_environment}"
        }
      }
    }]
  })

  depends_on = [aws_iam_openid_connect_provider.github]
}

# ---------------------------------------------------------------------------
# Terraform state bucket (used only by the deploy workflow)
# ---------------------------------------------------------------------------

resource "aws_s3_bucket" "state" {
  bucket = "${local.prefix}-tfstate-${local.account_id}"
}

resource "aws_s3_bucket_versioning" "state" {
  bucket = aws_s3_bucket.state.id

  versioning_configuration {
    status = "Enabled"
  }
}

resource "aws_s3_bucket_server_side_encryption_configuration" "state" {
  bucket = aws_s3_bucket.state.id

  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

resource "aws_s3_bucket_public_access_block" "state" {
  bucket                  = aws_s3_bucket.state.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_ownership_controls" "state" {
  bucket = aws_s3_bucket.state.id

  rule {
    object_ownership = "BucketOwnerEnforced"
  }
}

# Old state versions are kept for 30 days, then removed.
resource "aws_s3_bucket_lifecycle_configuration" "state" {
  bucket = aws_s3_bucket.state.id

  rule {
    id     = "expire-old-state-versions"
    status = "Enabled"

    filter {}

    noncurrent_version_expiration {
      noncurrent_days = 30
    }
  }

  depends_on = [aws_s3_bucket_versioning.state]
}

resource "aws_s3_bucket_policy" "state" {
  bucket = aws_s3_bucket.state.id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid       = "DenyInsecureTransport"
      Effect    = "Deny"
      Principal = "*"
      Action    = "s3:*"
      Resource  = [aws_s3_bucket.state.arn, "${aws_s3_bucket.state.arn}/*"]
      Condition = { Bool = { "aws:SecureTransport" = "false" } }
    }]
  })

  depends_on = [aws_s3_bucket_public_access_block.state]
}

# ---------------------------------------------------------------------------
# What the deploy role may do
# ---------------------------------------------------------------------------
# Wherever the service puts the resource name in the ARN, the role is limited to names
# that start with the prefix. Where it cannot be (ids chosen by AWS, or calls that do
# not support resource-level permissions), the statement says why.
# The policy is split in two because one managed policy holds at most 6,144 characters.

resource "aws_iam_policy" "deploy_core" {
  name        = "${local.prefix}-github-deploy-core"
  description = "SettleDesk deploy: state, storage, queues, tables, functions, roles."

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid      = "TerraformStateObject"
        Effect   = "Allow"
        Action   = ["s3:DeleteObject", "s3:GetObject", "s3:PutObject"]
        Resource = ["${aws_s3_bucket.state.arn}/${local.state_key}", "${aws_s3_bucket.state.arn}/${local.state_key}.tflock"]
      },
      {
        Sid      = "TerraformStateBucket"
        Effect   = "Allow"
        Action   = ["s3:ListBucket"]
        Resource = [aws_s3_bucket.state.arn]
      },
      {
        # The documents and web buckets: <prefix>-documents-<suffix>, <prefix>-web-<suffix>.
        # Object access is for syncing the Angular bundle to the web bucket.
        Sid    = "AppBuckets"
        Effect = "Allow"
        Action = ["s3:*"]
        Resource = [
          "arn:aws:s3:::${local.prefix}-documents-*",
          "arn:aws:s3:::${local.prefix}-web-*",
          "arn:aws:s3:::${local.prefix}-web-*/*",
        ]
      },
      {
        Sid      = "Queues"
        Effect   = "Allow"
        Action   = ["sqs:*"]
        Resource = ["arn:aws:sqs:${local.region}:${local.account_id}:${local.prefix}-*"]
      },
      {
        Sid      = "Tables"
        Effect   = "Allow"
        Action   = ["dynamodb:*"]
        Resource = ["arn:aws:dynamodb:${local.region}:${local.account_id}:table/${local.prefix}-*"]
      },
      {
        Sid      = "Functions"
        Effect   = "Allow"
        Action   = ["lambda:*"]
        Resource = ["arn:aws:lambda:${local.region}:${local.account_id}:function:${local.prefix}-*"]
      },
      {
        # Event source mappings have ids chosen by AWS. The condition limits the calls
        # that support it to mappings of this stack's functions; the list and get calls
        # do not support resource-level permissions.
        Sid      = "EventSourceMappings"
        Effect   = "Allow"
        Action   = ["lambda:CreateEventSourceMapping", "lambda:DeleteEventSourceMapping", "lambda:UpdateEventSourceMapping"]
        Resource = ["*"]
        Condition = {
          StringLike = { "lambda:FunctionArn" = "arn:aws:lambda:${local.region}:${local.account_id}:function:${local.prefix}-*" }
        }
      },
      {
        Sid      = "EventSourceMappingsRead"
        Effect   = "Allow"
        Action   = ["lambda:GetEventSourceMapping", "lambda:ListEventSourceMappings", "lambda:ListTags", "lambda:TagResource", "lambda:UntagResource"]
        Resource = ["*"]
      },
      {
        Sid    = "RolesOfThisStack"
        Effect = "Allow"
        Action = [
          "iam:CreateRole",
          "iam:DeleteRole",
          "iam:DeleteRolePolicy",
          "iam:GetRole",
          "iam:GetRolePolicy",
          "iam:ListAttachedRolePolicies",
          "iam:ListInstanceProfilesForRole",
          "iam:ListRolePolicies",
          "iam:PutRolePolicy",
          "iam:TagRole",
          "iam:UntagRole",
          "iam:UpdateAssumeRolePolicy",
          "iam:UpdateRole",
        ]
        Resource = ["arn:aws:iam::${local.account_id}:role/${local.prefix}-*"]
      },
      {
        # The deploy role must never change itself.
        Sid      = "NeverTheDeployRoleItself"
        Effect   = "Deny"
        Action   = ["iam:*"]
        Resource = ["arn:aws:iam::${local.account_id}:role/${local.prefix}-github-deploy"]
      },
      {
        Sid      = "PassRolesOnlyToTheServicesOfThisStack"
        Effect   = "Allow"
        Action   = ["iam:PassRole"]
        Resource = ["arn:aws:iam::${local.account_id}:role/${local.prefix}-*"]
        Condition = {
          StringEquals = { "iam:PassedToService" = ["lambda.amazonaws.com", "states.amazonaws.com", "scheduler.amazonaws.com"] }
        }
      },
      {
        Sid      = "Secrets"
        Effect   = "Allow"
        Action   = ["ssm:AddTagsToResource", "ssm:DeleteParameter", "ssm:GetParameter", "ssm:GetParameters", "ssm:ListTagsForResource", "ssm:PutParameter", "ssm:RemoveTagsFromResource"]
        Resource = ["arn:aws:ssm:${local.region}:${local.account_id}:parameter/${local.prefix}/*"]
      },
      {
        # ssm:DescribeParameters does not support resource-level permissions.
        Sid      = "SecretsDescribe"
        Effect   = "Allow"
        Action   = ["ssm:DescribeParameters"]
        Resource = ["*"]
      },
    ]
  })
}

resource "aws_iam_policy" "deploy_platform" {
  name        = "${local.prefix}-github-deploy-platform"
  description = "SettleDesk deploy: logs, state machine, schedule, CloudFront, DSQL, alarms, budget."

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "LogGroups"
        Effect = "Allow"
        Action = ["logs:CreateLogGroup", "logs:DeleteLogGroup", "logs:DeleteRetentionPolicy", "logs:ListTagsForResource", "logs:PutRetentionPolicy", "logs:TagResource", "logs:UntagResource"]
        Resource = [
          "arn:aws:logs:${local.region}:${local.account_id}:log-group:/aws/lambda/${local.prefix}-*",
          "arn:aws:logs:${local.region}:${local.account_id}:log-group:/aws/vendedlogs/states/${local.prefix}-*",
        ]
      },
      {
        # Describe and the log delivery calls (made when the state machine's logging is
        # configured) do not support resource-level permissions.
        Sid    = "LogsAccountLevel"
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
      {
        Sid      = "StateMachine"
        Effect   = "Allow"
        Action   = ["states:*"]
        Resource = ["arn:aws:states:${local.region}:${local.account_id}:stateMachine:${local.prefix}-*"]
      },
      {
        Sid      = "Schedule"
        Effect   = "Allow"
        Action   = ["scheduler:*"]
        Resource = ["arn:aws:scheduler:${local.region}:${local.account_id}:schedule/default/${local.prefix}-*"]
      },
      {
        # CloudFront ids are chosen by AWS, so names cannot be used in the ARN.
        # The list is limited to the calls this stack needs, plus invalidations.
        Sid    = "CloudFront"
        Effect = "Allow"
        Action = [
          "cloudfront:CreateDistribution",
          "cloudfront:CreateFunction",
          "cloudfront:CreateInvalidation",
          "cloudfront:CreateOriginAccessControl",
          "cloudfront:DeleteDistribution",
          "cloudfront:DeleteFunction",
          "cloudfront:DeleteOriginAccessControl",
          "cloudfront:DescribeFunction",
          "cloudfront:GetDistribution",
          "cloudfront:GetDistributionConfig",
          "cloudfront:GetFunction",
          "cloudfront:GetInvalidation",
          "cloudfront:GetOriginAccessControl",
          "cloudfront:GetOriginAccessControlConfig",
          "cloudfront:ListTagsForResource",
          "cloudfront:PublishFunction",
          "cloudfront:TagResource",
          "cloudfront:UntagResource",
          "cloudfront:UpdateDistribution",
          "cloudfront:UpdateFunction",
          "cloudfront:UpdateOriginAccessControl",
        ]
        Resource = ["*"]
      },
      {
        # Cluster ids are chosen by AWS. Creating is only allowed with the Project tag,
        # and every other call only on clusters that carry it.
        Sid       = "DsqlCreate"
        Effect    = "Allow"
        Action    = ["dsql:CreateCluster", "dsql:TagResource"]
        Resource  = ["arn:aws:dsql:${local.region}:${local.account_id}:cluster/*"]
        Condition = { StringEquals = { "aws:RequestTag/Project" = "SettleDesk" } }
      },
      {
        Sid       = "DsqlManage"
        Effect    = "Allow"
        Action    = ["dsql:DeleteCluster", "dsql:GetCluster", "dsql:GetVpcEndpointServiceName", "dsql:ListTagsForResource", "dsql:UpdateCluster"]
        Resource  = ["arn:aws:dsql:${local.region}:${local.account_id}:cluster/*"]
        Condition = { StringEquals = { "aws:ResourceTag/Project" = "SettleDesk" } }
      },
      {
        # Aurora DSQL creates its service-linked role on the first cluster.
        Sid       = "DsqlServiceLinkedRole"
        Effect    = "Allow"
        Action    = ["iam:CreateServiceLinkedRole"]
        Resource  = ["arn:aws:iam::${local.account_id}:role/aws-service-role/dsql.amazonaws.com/*"]
        Condition = { StringEquals = { "iam:AWSServiceName" = "dsql.amazonaws.com" } }
      },
      {
        Sid      = "AlarmTopic"
        Effect   = "Allow"
        Action   = ["sns:*"]
        Resource = ["arn:aws:sns:${local.region}:${local.account_id}:${local.prefix}-*"]
      },
      {
        Sid      = "Alarms"
        Effect   = "Allow"
        Action   = ["cloudwatch:DeleteAlarms", "cloudwatch:DescribeAlarms", "cloudwatch:ListTagsForResource", "cloudwatch:PutMetricAlarm", "cloudwatch:TagResource", "cloudwatch:UntagResource"]
        Resource = ["arn:aws:cloudwatch:${local.region}:${local.account_id}:alarm:${local.prefix}-*"]
      },
      {
        Sid      = "Budget"
        Effect   = "Allow"
        Action   = ["budgets:ModifyBudget", "budgets:ViewBudget", "budgets:ListTagsForResource", "budgets:TagResource", "budgets:UntagResource"]
        Resource = ["arn:aws:budgets::${local.account_id}:budget/${local.prefix}-*"]
      },
    ]
  })
}

resource "aws_iam_role_policy_attachment" "deploy_core" {
  role       = aws_iam_role.deploy.name
  policy_arn = aws_iam_policy.deploy_core.arn
}

resource "aws_iam_role_policy_attachment" "deploy_platform" {
  role       = aws_iam_role.deploy.name
  policy_arn = aws_iam_policy.deploy_platform.arn
}
