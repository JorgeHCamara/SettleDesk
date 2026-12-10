#!/bin/sh
# One-shot bootstrap for the local AWS resources in LocalStack. Safe to run again:
# every step checks for the resource first or uses a call that is idempotent.
#
# Creates: the documents bucket, ingest-queue and match-queue with their dead-letter
# queues, the DynamoDB tables, the extract Lambda with its SQS event source mapping,
# and the S3 notification that sends incoming/ uploads to ingest-queue.
# The state machine and the schedule are added in later phases.
set -eu

BUCKET="${DOCUMENTS_BUCKET:-settledesk-documents}"
LEDGER_TABLE="${LEDGER_TABLE:-settledesk-ledger}"
IDEMPOTENCY_TABLE="${IDEMPOTENCY_TABLE:-settledesk-idempotency}"
EVENTS_TABLE="${EVENTS_TABLE:-settledesk-events}"
MAX_RECEIVE_COUNT="${MAX_RECEIVE_COUNT:-3}"
LAMBDA_TIMEOUT_SECONDS="${LAMBDA_TIMEOUT_SECONDS:-10}"
# SQS guidance for Lambda: visibility timeout of at least six times the function timeout.
VISIBILITY_TIMEOUT_SECONDS=$((LAMBDA_TIMEOUT_SECONDS * 6 + 5))
EXTRACT_FUNCTION="${EXTRACT_FUNCTION:-settledesk-extract}"
EXTRACT_PACKAGE="${EXTRACT_PACKAGE:-/lambda/extract.zip}"
EXTRACTION_PROVIDER="${EXTRACTION_PROVIDER:-Deterministic}"
# LocalStack does not check IAM. The role only has to look like an ARN.
LAMBDA_ROLE="arn:aws:iam::000000000000:role/settledesk-lambda"

log() { echo "bootstrap: $*"; }

queue_arn() {
  aws sqs get-queue-attributes --queue-url "$1" --attribute-names QueueArn \
    --query 'Attributes.QueueArn' --output text
}

# ensure_queue_pair <queue> <dead-letter queue>: prints the queue URL.
ensure_queue_pair() {
  dlq_url=$(aws sqs create-queue --queue-name "$2" --query QueueUrl --output text)
  dlq_arn=$(queue_arn "$dlq_url")
  queue_url=$(aws sqs create-queue --queue-name "$1" --query QueueUrl --output text)
  cat > /tmp/queue-attributes.json <<JSON
{
  "VisibilityTimeout": "${VISIBILITY_TIMEOUT_SECONDS}",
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
INGEST_QUEUE_URL=$(ensure_queue_pair ingest-queue ingest-dlq)
MATCH_QUEUE_URL=$(ensure_queue_pair match-queue match-dlq)
INGEST_QUEUE_ARN=$(queue_arn "$INGEST_QUEUE_URL")
log "queues ready: $INGEST_QUEUE_URL, $MATCH_QUEUE_URL (visibility ${VISIBILITY_TIMEOUT_SECONDS}s, maxReceiveCount ${MAX_RECEIVE_COUNT})"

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

# 4. Extract Lambda. LocalStack gives the function AWS_ENDPOINT_URL, AWS_REGION and credentials.
LAMBDA_ENVIRONMENT="Variables={Aws__DocumentsBucket=${BUCKET},Aws__LedgerTable=${LEDGER_TABLE},Aws__MatchQueueName=match-queue,Extraction__Provider=${EXTRACTION_PROVIDER},Pipeline__MaxReceiveCount=${MAX_RECEIVE_COUNT}}"
if aws lambda get-function --function-name "$EXTRACT_FUNCTION" >/dev/null 2>&1; then
  aws lambda update-function-code --function-name "$EXTRACT_FUNCTION" --zip-file "fileb://${EXTRACT_PACKAGE}" >/dev/null
  aws lambda wait function-updated-v2 --function-name "$EXTRACT_FUNCTION"
  aws lambda update-function-configuration --function-name "$EXTRACT_FUNCTION" \
    --timeout "$LAMBDA_TIMEOUT_SECONDS" --environment "$LAMBDA_ENVIRONMENT" >/dev/null
  aws lambda wait function-updated-v2 --function-name "$EXTRACT_FUNCTION"
  log "updated function $EXTRACT_FUNCTION"
else
  aws lambda create-function --function-name "$EXTRACT_FUNCTION" \
    --runtime dotnet10 --architectures x86_64 \
    --handler "SettleDesk.Workers.Extract::SettleDesk.Workers.Extract.Function::HandleAsync" \
    --zip-file "fileb://${EXTRACT_PACKAGE}" \
    --role "$LAMBDA_ROLE" --timeout "$LAMBDA_TIMEOUT_SECONDS" --memory-size 512 \
    --environment "$LAMBDA_ENVIRONMENT" >/dev/null
  aws lambda wait function-active-v2 --function-name "$EXTRACT_FUNCTION"
  log "created function $EXTRACT_FUNCTION"
fi

# 5. ingest-queue drives the function. Failed messages are reported one by one.
MAPPING_COUNT=$(aws lambda list-event-source-mappings --function-name "$EXTRACT_FUNCTION" \
  --event-source-arn "$INGEST_QUEUE_ARN" --query 'length(EventSourceMappings)' --output text)
if [ "$MAPPING_COUNT" = "0" ]; then
  aws lambda create-event-source-mapping --function-name "$EXTRACT_FUNCTION" \
    --event-source-arn "$INGEST_QUEUE_ARN" --batch-size 5 \
    --function-response-types ReportBatchItemFailures >/dev/null
  log "created event source mapping ingest-queue -> $EXTRACT_FUNCTION"
else
  log "event source mapping ingest-queue -> $EXTRACT_FUNCTION already exists"
fi

# 6. Every object created under incoming/ sends a message to ingest-queue. Set last, so the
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
