# RB-002: ingest-dlq-not-empty

| | |
|---|---|
| Alert | `ingest-dlq-not-empty` (Grafana, folder SettleDesk) |
| Severity | high |
| Fires when | the dead-letter queue `ingest-dlq` has held at least one message for 5 minutes. The same runbook serves `match-dlq-not-empty`. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |

## What it means

A message failed three deliveries and SQS moved it aside. In `ingest-dlq` it is an S3 notification for a document the extract function could not read. In `match-dlq` it is a document that was extracted but could not be matched and written to the database. The ledger item of that document is `NEEDS_ATTENTION`.

## Impact

Each message is one document that will not move until a person acts. Other documents are not affected.

## First look

1. Dashboard [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): **Messages in dead-letter queues** and **Documents by ledger status**.
2. Panel **Pipeline warnings and errors**: open a line and choose **All logs for this document**.

## Diagnose

1. Read the messages without consuming them (visibility timeout 0 leaves them in place):<br>`docker compose exec localstack awslocal sqs receive-message --queue-url http://localhost:4566/000000000000/ingest-dlq --visibility-timeout 0 --max-number-of-messages 10`<br>The object key in the body is `incoming/<submissionId>/<documentId>.pdf`.
2. Read why it failed: in Explore, `{service=~"api|worker-.+"} | documentId="<id>"`, or the **Review** page of the document in the app, which lists every attempt with its error.
3. Decide which case it is. **The document is bad** (corrupt or not a PDF, as `samples/documents/corrupt-invoice.pdf`): retrying cannot help. **The system was at fault** (a dependency was down, a bug since fixed): retrying will work.

## Fix

1. System at fault, now fixed: send the messages back to their source queue.<br>`docker compose exec localstack awslocal sqs start-message-move-task --source-arn arn:aws:sqs:ca-central-1:000000000000:ingest-dlq`<br>For the match stage use `match-dlq` in the ARN.
2. Bad document: ask the uploader (the broker or forwarder named on the submission) for a readable copy; they upload it as a new submission. Then remove the dead message with the `ReceiptHandle` from step 1 of Diagnose:<br>`docker compose exec localstack awslocal sqs delete-message --queue-url http://localhost:4566/000000000000/ingest-dlq --receipt-handle <ReceiptHandle>`<br>The file stays in S3 and the ledger item stays `NEEDS_ATTENTION` as the record of what happened.

## Verify

1. `docker compose exec localstack awslocal sqs get-queue-attributes --queue-url http://localhost:4566/000000000000/ingest-dlq --attribute-names ApproximateNumberOfMessages` reports 0.
2. The alert returns to Normal in Grafana within a minute, and a redriven document reaches **Completed**.

## Afterwards

Incident INC-017 (a corrupt PDF in the dead-letter queue) is the practice case for this runbook. The failure injector and the end-to-end drill arrive in Phase 5; until then the steps above were checked command by command, not as one drill.

Commands assume the local stack (`make up`) and are run from the repository root.
`awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
