#!/bin/sh
# One-shot bootstrap for the local AWS resources in LocalStack. Safe to run again:
# every step checks for the resource first or uses a call that is idempotent.
#
# Creates: the documents bucket, ingest-queue and match-queue with their dead-letter
# queues, the DynamoDB tables, the extract and match Lambdas with their SQS event source
# mappings, the S3 notification that sends incoming/ uploads to ingest-queue, the reconcile
# Lambda, the reconciliation state machine and the nightly schedule that starts it.
set -eu

BUCKET="${DOCUMENTS_BUCKET:-settledesk-documents}"
LEDGER_TABLE="${LEDGER_TABLE:-settledesk-ledger}"
IDEMPOTENCY_TABLE="${IDEMPOTENCY_TABLE:-settledesk-idempotency}"
EVENTS_TABLE="${EVENTS_TABLE:-settledesk-events}"
LAB_TABLE="${LAB_TABLE:-settledesk-lab}"
# "true" lets the functions read the practice-failure flags. Never set in AWS.
LAB_ENABLED="${LAB_ENABLED:-false}"
MAX_RECEIVE_COUNT="${MAX_RECEIVE_COUNT:-3}"
LAMBDA_TIMEOUT_SECONDS="${LAMBDA_TIMEOUT_SECONDS:-10}"
# The managed runtime of every function. Only an emulator that does not know dotnet10 yet
# needs another value (it then has to map that runtime to a .NET 10 image itself).
LAMBDA_RUNTIME="${LAMBDA_RUNTIME:-dotnet10}"
# The match Lambda opens a database connection on a cold start, so it gets longer.
MATCH_LAMBDA_TIMEOUT_SECONDS="${MATCH_LAMBDA_TIMEOUT_SECONDS:-30}"
EXTRACT_FUNCTION="${EXTRACT_FUNCTION:-settledesk-extract}"
EXTRACT_PACKAGE="${EXTRACT_PACKAGE:-/lambda/extract.zip}"
MATCH_FUNCTION="${MATCH_FUNCTION:-settledesk-match}"
MATCH_PACKAGE="${MATCH_PACKAGE:-/lambda/match.zip}"
RECONCILE_FUNCTION="${RECONCILE_FUNCTION:-settledesk-reconcile}"
RECONCILE_PACKAGE="${RECONCILE_PACKAGE:-/lambda/reconcile.zip}"
# The reconcile Lambda reads every table and scans the ledger.
RECONCILE_LAMBDA_TIMEOUT_SECONDS="${RECONCILE_LAMBDA_TIMEOUT_SECONDS:-120}"
RECONCILE_STATE_MACHINE="${RECONCILE_STATE_MACHINE:-settledesk-reconcile}"
RECONCILE_DEFINITION="${RECONCILE_DEFINITION:-/bootstrap/reconcile.asl.json}"
RECONCILE_SCHEDULE="${RECONCILE_SCHEDULE:-settledesk-nightly-reconcile}"
# 06:00 UTC every day: after midnight in every Canadian time zone.
RECONCILE_SCHEDULE_EXPRESSION="${RECONCILE_SCHEDULE_EXPRESSION:-cron(0 6 * * ? *)}"
EXTRACTION_PROVIDER="${EXTRACTION_PROVIDER:-Deterministic}"
ANTHROPIC_API_KEY="${ANTHROPIC_API_KEY:-}"
ANTHROPIC_MODEL="${ANTHROPIC_MODEL:-claude-haiku-5-5}"
DATABASE_PROVIDER="${DATABASE_PROVIDER:-SqlServer}"
MATCHING_TOLERANCE_PERCENT="${MATCHING_TOLERANCE_PERCENT:-0.5}"
# Where the functions push their metrics (OTLP over HTTP). Empty turns the export off.
METRICS_OTLP_ENDPOINT="${METRICS_OTLP_ENDPOINT:-}"
if [ -n "$METRICS_OTLP_ENDPOINT" ]; then METRICS_PROVIDER=Otlp; else METRICS_PROVIDER=None; fi
# Where the functions send traces. Empty means none (the compose profile "tracing" sets it).
TRACING_OTLP_ENDPOINT="${TRACING_OTLP_ENDPOINT:-}"
: "${DATABASE_CONNECTION_STRING:?Set DATABASE_CONNECTION_STRING (the match Lambda writes invoices to the database)}"
# LocalStack does not check IAM. The role only has to look like an ARN.
LAMBDA_ROLE="arn:aws:iam::000000000000:role/settledesk-lambda"

log() { echo "bootstrap: $*"; }

queue_arn() {
  aws sqs get-queue-attributes --queue-url "$1" --attribute-names QueueArn \
    --query 'Attributes.QueueArn' --output text
}

# json_string <value>: the value as a JSON string literal.
json_string() {
  printf '"%s"' "$(printf '%s' "$1" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g')"
}

# ensure_queue_pair <queue> <dead-letter queue> <function timeout>: prints the queue URL.
# SQS guidance for Lambda: visibility timeout of at least six times the function timeout.
ensure_queue_pair() {
  visibility=$(($3 * 6 + 5))
  dlq_url=$(aws sqs create-queue --queue-name "$2" --query QueueUrl --output text)
  dlq_arn=$(queue_arn "$dlq_url")
  queue_url=$(aws sqs create-queue --queue-name "$1" --query QueueUrl --output text)
  cat > /tmp/queue-attributes.json <<JSON
{
  "VisibilityTimeout": "${visibility}",
  "RedrivePolicy": "{\"deadLetterTargetArn\":\"${dlq_arn}\",\"maxReceiveCount\":\"${MAX_RECEIVE_COUNT}\"}"
}
JSON
  aws sqs set-queue-attributes --queue-url "$queue_url" --attributes file:///tmp/queue-attributes.json
  echo "$queue_url"
}

# ensure_table <name> <ttl attribute or "-"> <create-table arguments...>
ensure_table() {
  table="$1"; ttl_attribute="$2"; shift 2
  if aws dynamodb describe-table --table-name "$table" >/dev/null 2>&1; then
    log "table $table already exists"
  else
    aws dynamodb create-table --table-name "$table" --billing-mode PAY_PER_REQUEST "$@" >/dev/null
    aws dynamodb wait table-exists --table-name "$table"
    log "created table $table"
  fi
  if [ "$ttl_attribute" != "-" ]; then
    aws dynamodb update-time-to-live --table-name "$table" \
      --time-to-live-specification "Enabled=true,AttributeName=$ttl_attribute" >/dev/null 2>&1 || true
  fi
}

log "endpoint ${AWS_ENDPOINT_URL}, region ${AWS_DEFAULT_REGION}"

# 1. Bucket
if aws s3api head-bucket --bucket "$BUCKET" >/dev/null 2>&1; then
  log "bucket $BUCKET already exists"
else
  aws s3api create-bucket --bucket "$BUCKET" \
    --create-bucket-configuration "LocationConstraint=${AWS_DEFAULT_REGION}" >/dev/null
  log "created bucket $BUCKET"
fi

# 2. Queues. A message goes to the dead-letter queue after MAX_RECEIVE_COUNT receives.
INGEST_QUEUE_URL=$(ensure_queue_pair ingest-queue ingest-dlq "$LAMBDA_TIMEOUT_SECONDS")
MATCH_QUEUE_URL=$(ensure_queue_pair match-queue match-dlq "$MATCH_LAMBDA_TIMEOUT_SECONDS")
INGEST_QUEUE_ARN=$(queue_arn "$INGEST_QUEUE_URL")
MATCH_QUEUE_ARN=$(queue_arn "$MATCH_QUEUE_URL")
log "queues ready: $INGEST_QUEUE_URL, $MATCH_QUEUE_URL (maxReceiveCount ${MAX_RECEIVE_COUNT})"

# 3. Tables, all on-demand. The idempotency and event items expire through their TTL attribute.
ensure_table "$LEDGER_TABLE" - \
  --attribute-definitions AttributeName=documentId,AttributeType=S \
  --key-schema AttributeName=documentId,KeyType=HASH
ensure_table "$IDEMPOTENCY_TABLE" expiresAt \
  --attribute-definitions AttributeName=idempotencyKey,AttributeType=S \
  --key-schema AttributeName=idempotencyKey,KeyType=HASH
ensure_table "$EVENTS_TABLE" expiresAt \
  --attribute-definitions AttributeName=documentId,AttributeType=S AttributeName=occurredAt,AttributeType=S \
  --key-schema AttributeName=documentId,KeyType=HASH AttributeName=occurredAt,KeyType=RANGE
# One item: the practice failures that are switched on (the production support lab).
ensure_table "$LAB_TABLE" -   --attribute-definitions AttributeName=flagSet,AttributeType=S   --key-schema AttributeName=flagSet,KeyType=HASH

# ensure_function <name> <handler> <package> <timeout> <environment file>
ensure_function() {
  if aws lambda get-function --function-name "$1" >/dev/null 2>&1; then
    aws lambda update-function-code --function-name "$1" --zip-file "fileb://$3" >/dev/null
    aws lambda wait function-updated-v2 --function-name "$1"
    aws lambda update-function-configuration --function-name "$1" \
      --timeout "$4" --environment "file://$5" >/dev/null
    aws lambda wait function-updated-v2 --function-name "$1"
    log "updated function $1"
  else
    aws lambda create-function --function-name "$1" \
      --runtime "$LAMBDA_RUNTIME" --architectures x86_64 --handler "$2" \
      --zip-file "fileb://$3" \
      --role "$LAMBDA_ROLE" --timeout "$4" --memory-size 512 \
      --environment "file://$5" >/dev/null
    aws lambda wait function-active-v2 --function-name "$1"
    log "created function $1"
  fi
}

# ensure_mapping <function> <queue ARN> <queue name>: the queue drives the function.
# Failed messages are reported one by one.
ensure_mapping() {
  mapping_count=$(aws lambda list-event-source-mappings --function-name "$1" \
    --event-source-arn "$2" --query 'length(EventSourceMappings)' --output text)
  if [ "$mapping_count" = "0" ]; then
    aws lambda create-event-source-mapping --function-name "$1" \
      --event-source-arn "$2" --batch-size 5 \
      --function-response-types ReportBatchItemFailures >/dev/null
    log "created event source mapping $3 -> $1"
  else
    log "event source mapping $3 -> $1 already exists"
  fi
}

# 4. Extract Lambda. LocalStack gives the functions AWS_ENDPOINT_URL, AWS_REGION and
#    credentials. The environment is written as JSON because values may hold commas and
#    semicolons. The files are never printed: they can hold the Claude key and the database password.
cat > /tmp/extract-environment.json <<JSON
{
  "Variables": {
    "Aws__DocumentsBucket": $(json_string "$BUCKET"),
    "Aws__LedgerTable": $(json_string "$LEDGER_TABLE"),
    "Aws__IdempotencyTable": $(json_string "$IDEMPOTENCY_TABLE"),
    "Aws__MatchQueueName": "match-queue",
    "Extraction__Provider": $(json_string "$EXTRACTION_PROVIDER"),
    "ANTHROPIC_API_KEY": $(json_string "$ANTHROPIC_API_KEY"),
    "ANTHROPIC_MODEL": $(json_string "$ANTHROPIC_MODEL"),
    "Metrics__Provider": "${METRICS_PROVIDER}",
    "Lab__Enabled": "${LAB_ENABLED}",
    "Aws__LabTable": $(json_string "$LAB_TABLE"),
    "Metrics__OtlpEndpoint": $(json_string "$METRICS_OTLP_ENDPOINT"),
    "Tracing__OtlpEndpoint": $(json_string "$TRACING_OTLP_ENDPOINT"),
    "Pipeline__MaxReceiveCount": "${MAX_RECEIVE_COUNT}"
  }
}
JSON
ensure_function "$EXTRACT_FUNCTION" "SettleDesk.Workers.Extract::SettleDesk.Workers.Extract.Function::HandleAsync" \
  "$EXTRACT_PACKAGE" "$LAMBDA_TIMEOUT_SECONDS" /tmp/extract-environment.json
ensure_mapping "$EXTRACT_FUNCTION" "$INGEST_QUEUE_ARN" ingest-queue

# 5. Match Lambda. It reads the extraction result from the ledger and writes invoices,
#    discrepancies and audit entries to the relational database.
cat > /tmp/match-environment.json <<JSON
{
  "Variables": {
    "Aws__DocumentsBucket": $(json_string "$BUCKET"),
    "Aws__LedgerTable": $(json_string "$LEDGER_TABLE"),
    "Aws__IdempotencyTable": $(json_string "$IDEMPOTENCY_TABLE"),
    "Aws__MatchQueueName": "match-queue",
    "Database__Provider": $(json_string "$DATABASE_PROVIDER"),
    "Database__ConnectionString": $(json_string "$DATABASE_CONNECTION_STRING"),
    "Matching__TolerancePercent": $(json_string "$MATCHING_TOLERANCE_PERCENT"),
    "Metrics__Provider": "${METRICS_PROVIDER}",
    "Lab__Enabled": "${LAB_ENABLED}",
    "Aws__LabTable": $(json_string "$LAB_TABLE"),
    "Metrics__OtlpEndpoint": $(json_string "$METRICS_OTLP_ENDPOINT"),
    "Tracing__OtlpEndpoint": $(json_string "$TRACING_OTLP_ENDPOINT"),
    "Pipeline__MaxReceiveCount": "${MAX_RECEIVE_COUNT}"
  }
}
JSON
ensure_function "$MATCH_FUNCTION" "SettleDesk.Workers.Match::SettleDesk.Workers.Match.Function::HandleAsync" \
  "$MATCH_PACKAGE" "$MATCH_LAMBDA_TIMEOUT_SECONDS" /tmp/match-environment.json
ensure_mapping "$MATCH_FUNCTION" "$MATCH_QUEUE_ARN" match-queue

# 6. Reconcile Lambda: the task of the reconciliation state machine. No queue drives it.
cat > /tmp/reconcile-environment.json <<JSON
{
  "Variables": {
    "Aws__DocumentsBucket": $(json_string "$BUCKET"),
    "Aws__LedgerTable": $(json_string "$LEDGER_TABLE"),
    "Aws__IdempotencyTable": $(json_string "$IDEMPOTENCY_TABLE"),
    "Database__Provider": $(json_string "$DATABASE_PROVIDER"),
    "Database__ConnectionString": $(json_string "$DATABASE_CONNECTION_STRING"),
    "Metrics__Provider": "${METRICS_PROVIDER}",
    "Metrics__OtlpEndpoint": $(json_string "$METRICS_OTLP_ENDPOINT"),
    "Tracing__OtlpEndpoint": $(json_string "$TRACING_OTLP_ENDPOINT")
  }
}
JSON
ensure_function "$RECONCILE_FUNCTION" "SettleDesk.Workers.Reconcile::SettleDesk.Workers.Reconcile.Function::HandleAsync" \
  "$RECONCILE_PACKAGE" "$RECONCILE_LAMBDA_TIMEOUT_SECONDS" /tmp/reconcile-environment.json
rm -f /tmp/extract-environment.json /tmp/match-environment.json /tmp/reconcile-environment.json

# 7. The state machine: reconcile, then report; retry, and record a failure before failing.
#    The definition is the file Terraform deploys, with the function ARN filled in.
RECONCILE_FUNCTION_ARN=$(aws lambda get-function --function-name "$RECONCILE_FUNCTION" \
  --query 'Configuration.FunctionArn' --output text)
sed "s|\${reconcile_function_arn}|${RECONCILE_FUNCTION_ARN}|g" "$RECONCILE_DEFINITION" > /tmp/reconcile.asl.json
ACCOUNT_ID=$(aws sts get-caller-identity --query Account --output text)
STATE_MACHINE_ARN="arn:aws:states:${AWS_DEFAULT_REGION}:${ACCOUNT_ID}:stateMachine:${RECONCILE_STATE_MACHINE}"
if aws stepfunctions describe-state-machine --state-machine-arn "$STATE_MACHINE_ARN" >/dev/null 2>&1; then
  aws stepfunctions update-state-machine --state-machine-arn "$STATE_MACHINE_ARN" \
    --definition file:///tmp/reconcile.asl.json >/dev/null
  log "updated state machine $RECONCILE_STATE_MACHINE"
else
  aws stepfunctions create-state-machine --name "$RECONCILE_STATE_MACHINE" \
    --definition file:///tmp/reconcile.asl.json --role-arn "$LAMBDA_ROLE" >/dev/null
  log "created state machine $RECONCILE_STATE_MACHINE"
fi

# 8. EventBridge Scheduler starts the state machine every night. The execution name is
#    generated, so each night is its own run.
cat > /tmp/schedule-target.json <<JSON
{
  "Arn": "${STATE_MACHINE_ARN}",
  "RoleArn": "${LAMBDA_ROLE}",
  "Input": "{}"
}
JSON
if aws scheduler get-schedule --name "$RECONCILE_SCHEDULE" >/dev/null 2>&1; then
  aws scheduler update-schedule --name "$RECONCILE_SCHEDULE" \
    --schedule-expression "$RECONCILE_SCHEDULE_EXPRESSION" --schedule-expression-timezone UTC \
    --flexible-time-window Mode=OFF --target file:///tmp/schedule-target.json >/dev/null
  log "updated schedule $RECONCILE_SCHEDULE ($RECONCILE_SCHEDULE_EXPRESSION)"
else
  aws scheduler create-schedule --name "$RECONCILE_SCHEDULE" \
    --schedule-expression "$RECONCILE_SCHEDULE_EXPRESSION" --schedule-expression-timezone UTC \
    --flexible-time-window Mode=OFF --target file:///tmp/schedule-target.json >/dev/null
  log "created schedule $RECONCILE_SCHEDULE ($RECONCILE_SCHEDULE_EXPRESSION)"
fi

# 9. Every object created under incoming/ sends a message to ingest-queue. Set last, so the
#    first upload already has a consumer. (On AWS the queue also needs a policy that lets S3
#    send to it; LocalStack does not check it. The Terraform in Phase 6 adds that policy.)
cat > /tmp/notification.json <<JSON
{
  "QueueConfigurations": [
    {
      "Id": "incoming-to-ingest-queue",
      "QueueArn": "${INGEST_QUEUE_ARN}",
      "Events": ["s3:ObjectCreated:*"],
      "Filter": { "Key": { "FilterRules": [ { "Name": "prefix", "Value": "incoming/" } ] } }
    }
  ]
}
JSON
aws s3api put-bucket-notification-configuration --bucket "$BUCKET" \
  --notification-configuration file:///tmp/notification.json
log "bucket $BUCKET notifies ingest-queue for incoming/"

log "done"
