# RB-005: idempotency-rejections-spike

## Alert

| | |
|---|---|
| Name | `idempotency-rejections-spike` (Grafana, folder SettleDesk) |
| Severity | low |
| Fires when | a stage dropped more than 5 duplicate deliveries in 10 minutes, for 1 minute. The label `stage` says which one. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |
| Practice failure | Lab page, **5. Duplicate delivery**, or `make lab-duplicate` |

## Symptoms

- None for users. The idempotency key did its job: each duplicate was dropped before it did any work.
- More invocations than documents on the workers dashboard.
- The ledger item of the document does not grow: a dropped duplicate writes no attempt.

In the drill of 2026-12-10 one packing list completed at 06:06:12 UTC and its match message was then delivered 6 more times between 06:06:48 and 06:08:30. The alert went pending at 06:07:06 and fired at 06:08:03. The document stayed `COMPLETED` with one `Match` attempt.

## Dashboards to open

1. [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers): duplicates dropped per stage, and stage duration against the function timeouts (10 s extract, 30 s match).
2. [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): **Deliveries per stage, last 5 minutes**. Many deliveries and few new documents is the picture of a duplicate storm.

## Loki queries

Which documents, on which delivery:

```logql
{service=~"worker-.+"} |= "Duplicate delivery"
```

The same, counted per document:

```logql
sum by (DocumentId) (count_over_time({service=~"worker-.+"} |= "Duplicate delivery" | json [10m]))
```

Redrives and reruns by an operator, which resend messages on purpose:

```logql
{service="api"} |~ "Redrive run|sent to .* again"
```

## Classification

| What you see | It is |
|---|---|
| One document, delivery number 1 every time, many copies within seconds or minutes | A sender is publishing the same message repeatedly. This is what the drill produces: 6 lines for one document, all `delivery 1`. |
| The same documents on delivery 2 or 3, stage duration near the timeout | The function finishes after the visibility timeout and SQS redelivers. A performance problem in the stage. |
| Many documents at once, right after a redrive | An operator redrove a dead-letter queue and some of those messages had already succeeded ([RB-002](RB-002-ingest-dlq-not-empty.md)). Harmless; it ends by itself. |
| Duplicates on the Extract stage, delivery 1, different submissions | The same file is being uploaded again and again. |

## Actions

1. Check the lab first: the failure injector logs `Practice failure "duplicate"` when it sends copies. If that is the cause, nothing needs to be done.
2. Confirm that nothing was duplicated. On the operator console open **Attempts** for one of the documents: there must be one successful `Match` attempt. On the settlement desk the invoice appears once.
3. Late finishes: find what is slow (the Database dashboard for the match stage, the extraction provider for the extract stage) and fix that. Raising the timeout hides it.
4. A repeating sender: find it. For uploads, `{service="api"} |= "POST" |= "/api/submissions"` shows who; talk to them. For a publisher inside the system, it is a defect: open an issue with the Loki lines.

## Verification

1. The Loki query for duplicates stops returning new lines.
2. The alert returns to Normal about 10 minutes after the last duplicate, because the rule counts over 10 minutes. In the drill the last duplicate was dropped at 06:08:30 and the alert was Normal at 06:17:09.

## Closing notes

- No incident report is needed when nothing was duplicated. Note the cause in the shift log.
- If a duplicate did create a second invoice, stop: that is a defect in the idempotency key. Treat it as severity high, keep the Loki lines and the ledger items of the document, and open an issue before anything else is released.
- The unique index on invoice reference and issuer is the last guard behind the key (ADR-0026). A `DbUpdateException` on that index in the match worker's log means the key was bypassed.

Commands assume the local stack (`make up`) and are run from the repository root.
