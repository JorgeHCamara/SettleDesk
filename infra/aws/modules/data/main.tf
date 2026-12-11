# DynamoDB tables (on-demand) and the Aurora DSQL cluster.
# Key schema and TTL attribute names are copied from infra/local/bootstrap/bootstrap.sh,
# which is the source of truth. The lab table is local only and is not created here.

resource "aws_dynamodb_table" "ledger" {
  name         = "${var.name_prefix}-ledger"
  billing_mode = "PAY_PER_REQUEST"
  hash_key     = "documentId"

  attribute {
    name = "documentId"
    type = "S"
  }
}

resource "aws_dynamodb_table" "idempotency" {
  name         = "${var.name_prefix}-idempotency"
  billing_mode = "PAY_PER_REQUEST"
  hash_key     = "idempotencyKey"

  attribute {
    name = "idempotencyKey"
    type = "S"
  }

  ttl {
    attribute_name = "expiresAt"
    enabled        = true
  }
}

resource "aws_dynamodb_table" "events" {
  name         = "${var.name_prefix}-events"
  billing_mode = "PAY_PER_REQUEST"
  hash_key     = "documentId"
  range_key    = "occurredAt"

  attribute {
    name = "documentId"
    type = "S"
  }

  attribute {
    name = "occurredAt"
    type = "S"
  }

  ttl {
    attribute_name = "expiresAt"
    enabled        = true
  }
}

# Single-Region Aurora DSQL cluster. It has no instances and no VPC: clients connect to a
# public endpoint with an IAM token. Encryption uses the AWS owned key (no KMS key cost).
resource "aws_dsql_cluster" "this" {
  deletion_protection_enabled = var.deletion_protection

  tags = {
    Name = "${var.name_prefix}-dsql"
  }
}
