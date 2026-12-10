# RB-005: idempotency-rejections-spike

| | |
|---|---|
| Alert | `idempotency-rejections-spike` (Grafana, folder SettleDesk) |
| Severity | low |
| Fires when | one stage dropped more than 5 duplicate deliveries in 10 minutes, for 1 minute. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |

## What it means

A worker received a message for work that was already done and dropped it; the idempotency key did its job and no invoice was created twice. SQS delivers at least once, so a few duplicates are normal. A spike means something is sending the same work repeatedly: a function that finishes after its visibility timeout, a redrive of messages that had in fact succeeded, or a client uploading the same file again and again.

## Impact

None on the data. It costs invocations and is an early sign of a timeout problem.

## First look

1. Dashboard [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers): **Duplicates dropped** per stage and **Stage duration** against the timeouts (10 s extract, 30 s match).
2. In Explore: `{service=~"worker-.+"} |= "Duplicate delivery"` shows which documents and which delivery number.

## Diagnose

1. Same documents, delivery 2 or 3, durations near the timeout: the function finishes late and SQS redelivers. That is a performance problem in the stage.
2. Many documents at once, right after a redrive: someone moved a dead-letter queue back ([RB-002](RB-002-ingest-dlq-not-empty.md)) and some of those messages had already succeeded. Harmless; it ends by itself.
3. Duplicates on Extract with delivery 1 and different submissions: the same file is being uploaded repeatedly. The API request log (`{service="api"} |= "POST" |= "/api/submissions"`) shows who.

## Fix

1. Late finishes: find what is slow (the Database dashboard for the match stage, extraction provider latency for the extract stage) and fix that. Raising the timeout hides it; if you do raise it, `ensure_queue_pair` in `infra/local/bootstrap/bootstrap.sh` keeps the visibility timeout at six times the function timeout.
2. Repeated uploads: talk to the uploader; the system is already protecting itself.

## Verify

1. **Duplicates dropped** falls back under 5 per 10 minutes and the alert returns to Normal.

## Afterwards

No incident report is needed unless duplicates produced a second invoice. That would be a defect in the idempotency key: stop and treat it as severity high.

Commands assume the local stack (`make up`) and are run from the repository root.
`awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
