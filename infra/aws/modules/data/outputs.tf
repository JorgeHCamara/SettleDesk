output "ledger_table" {
  value = { name = aws_dynamodb_table.ledger.name, arn = aws_dynamodb_table.ledger.arn }
}

output "idempotency_table" {
  value = { name = aws_dynamodb_table.idempotency.name, arn = aws_dynamodb_table.idempotency.arn }
}

output "events_table" {
  value = { name = aws_dynamodb_table.events.name, arn = aws_dynamodb_table.events.arn }
}

output "dsql_cluster_identifier" {
  value = aws_dsql_cluster.this.identifier
}

output "dsql_cluster_arn" {
  value = aws_dsql_cluster.this.arn
}

# Public endpoint format from the Aurora DSQL user guide:
# <cluster identifier>.dsql.<region>.on.aws
# https://docs.aws.amazon.com/aurora-dsql/latest/userguide/SECTION_authentication-token.html
output "dsql_endpoint" {
  value = "${aws_dsql_cluster.this.identifier}.dsql.${var.aws_region}.on.aws"
}
