# RB-001: lambda-error-rate-high

| | |
|---|---|
| Alert | `lambda-error-rate-high` (Grafana, folder SettleDesk) |
| Severity | high |
| Fires when | more than 20 percent of the deliveries of one stage (Extract or Match) failed over 10 minutes, for 2 minutes. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |

## What it means

A worker function received messages and threw. SQS delivers each message up to three times; after the third failure the message moves to the dead-letter queue and the document shows **Needs attention**. One unreadable PDF produces three failures and can fire this alert on a quiet system; many different documents failing points at a dependency or a bad release.

## Impact

Uploads are accepted but documents stop at **Received** (extract failing) or **Extracted** (match failing). No invoice is created for them, so nothing is wrongly settled.

## First look

1. Dashboard [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers): which stage is failing, and whether durations sit at the timeout (10 s extract, 30 s match).
2. Panel **Worker log** on the same dashboard, or in Explore: `{service=~"worker-.+"} | level="Error"`.
3. Dashboard [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): are the dead-letter queues filling?

## Diagnose

1. Count the distinct documents in the errors. One or two documents: it is the documents (corrupt file, missing contract). Go to [RB-002](RB-002-ingest-dlq-not-empty.md) once they reach the dead-letter queue.
2. Many documents with the same exception: read the exception. `AmazonS3Exception` or `AmazonDynamoDBException` means LocalStack is unhealthy (`make ps`). `SqlException` on the match stage means SQL Server; see the [Database dashboard](http://localhost:3000/d/settledesk-db/database).
3. Durations at the timeout with no exception: the function is being killed. `docker compose logs localstack --since 15m | grep -i "timed out"`.
4. Failures that started right after `make up` rebuilt the images: a bad build of the function. `docker compose logs bootstrap` shows which package was deployed.

## Fix

1. Dependency down: bring it back (`docker compose up -d localstack sqlserver`). Messages still in the queues are retried on their own.
2. Bad build: fix the code, then `docker compose up --build bootstrap` redeploys both functions.
3. Messages that already reached a dead-letter queue are not retried on their own. Follow [RB-002](RB-002-ingest-dlq-not-empty.md) to send them back.

## Verify

1. **Failure share** on the Lambda workers dashboard returns to 0 within 10 minutes of the last failure.
2. Upload `samples/documents/commercial-invoice-INV-8841.pdf` again under a new submission and watch it reach **Completed**.

## Afterwards

Record what failed and why in `docs/incidents/`. If the cause was a document the extractor should have handled, add it to the extractor tests.

Commands assume the local stack (`make up`) and are run from the repository root.
`awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
