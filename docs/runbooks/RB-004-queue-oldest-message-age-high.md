# RB-004: queue-oldest-message-age-high

| | |
|---|---|
| Alert | `queue-oldest-message-age-high` (Grafana, folder SettleDesk) |
| Severity | medium |
| Fires when | the oldest unfinished document behind `ingest-queue` or `match-queue` has waited more than 5 minutes, for 2 minutes. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |

## What it means

Work is arriving and not being finished. The age is read from the ledger: for `ingest-queue` the oldest document still `RECEIVED` or `EXTRACTING`, for `match-queue` the oldest still `EXTRACTED` or `MATCHING` (ADR-0033). A document that fails goes to `NEEDS_ATTENTION` after about two minutes and stops counting, so five minutes means the worker is not running at all, or is far behind.

## Impact

Uploaded documents sit at **Received** or **Extracted**. Invoices are not created until the queue drains. Nothing is lost; SQS keeps messages for 4 days.

## First look

1. Dashboard [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): **Queue depth** (waiting against in flight) and **Oldest unfinished document**.
2. Dashboard [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers): **Execution environments reporting** shows whether each function has run recently.

## Diagnose

1. Waiting high, in flight 0, no worker activity: the function is not being invoked. Check the event source mapping:<br>`docker compose exec localstack awslocal lambda list-event-source-mappings --query "EventSourceMappings[].[EventSourceArn,State]"`<br>Both should be `Enabled`.
2. No mappings or no functions at all: the bootstrap did not finish. `docker compose logs bootstrap` ends with the step that failed.
3. In flight high and failures on the workers dashboard: the worker runs and fails; this will become [RB-001](RB-001-lambda-error-rate-high.md) and [RB-002](RB-002-ingest-dlq-not-empty.md).
4. Queue depth 0 but the age keeps growing: the message was lost before the queue (the S3 notification is missing) or the ledger item is stale. `docker compose exec localstack awslocal s3api get-bucket-notification-configuration --bucket settledesk-documents` must list `ingest-queue`.

## Fix

1. Bootstrap incomplete, mapping or notification missing: `docker compose up bootstrap` is safe to run again; it creates only what is missing.
2. Mapping `Disabled`: `docker compose exec localstack awslocal lambda update-event-source-mapping --uuid <UUID> --enabled`.
3. A document whose message is gone for good: ask for it to be uploaded again as a new submission.

## Verify

1. **Queue depth** falls to 0 and **Oldest unfinished document** returns to 0; the alert returns to Normal.

## Afterwards

If messages were lost, write down how in `docs/incidents/`: a queue that silently loses work is the failure this system exists to prevent.

Commands assume the local stack (`make up`) and are run from the repository root.
`awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
