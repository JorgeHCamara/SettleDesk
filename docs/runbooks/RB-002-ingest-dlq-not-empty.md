# RB-002: ingest-dlq-not-empty

The same runbook serves `match-dlq-not-empty`; read `match` for `ingest` in the commands.

## Alert

| | |
|---|---|
| Name | `ingest-dlq-not-empty` and `match-dlq-not-empty` (Grafana, folder SettleDesk) |
| Severity | high |
| Fires when | the dead-letter queue has held at least one message for 5 minutes. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |
| Practice failure | Lab page, **1. Poison message**, or `make lab-poison`; `make lab-dlq-fill` for several at once |

## Symptoms

- One document per message shows **Needs attention** and will not move until a person acts. Other documents are not affected.
- In `ingest-dlq` the message is the S3 notification of a document the extract function failed three times. In `match-dlq` it is a document that was extracted but could not be matched and written to the database.
- `queue-oldest-message-age-high` may show as suppressed in Alertmanager: a dead-lettered document that never finished also counts as the oldest unfinished one, and the dead-letter alert inhibits it.

In the drill of 2026-12-10 four documents reached `ingest-dlq` by 06:54:03 UTC and the alert fired with "4 message(s) have been in ingest-dlq for 5 minutes".

## Dashboards to open

1. [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): **Messages in dead-letter queues**, **Documents by ledger status** and **Pipeline warnings and errors**. Put a document id in the `documentId` field at the top for **Everything about document**.
2. The operator console in the app (`/operations`, role Operator): queue depths, the messages of each dead-letter queue with the document, its ledger status and its last error, and the buttons used below.
3. [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers), to see whether the stage is still failing now.

## Loki queries

Why each delivery failed:

```logql
{service=~"worker-.+"} |= "failed on delivery"
```

One document from upload to now:

```logql
{service=~"api|worker-.+"} | documentId="<document id>"
```

What operators have done (redrives, reruns, quarantines):

```logql
{service="api"} |~ "(?i)redrive|sent to .* again|quarantin"
```

## Classification

Open the operator console, or run `make lab-status`, and read the last error of each message.

| Last error | It is | Do |
|---|---|---|
| The same error on every message, and it names a dependency or a timeout | The system was at fault. Retrying will work once the cause is fixed. | Fix the cause ([RB-001](RB-001-lambda-error-rate-high.md)), then redrive. |
| An error that names the document, such as `DocumentUnreadableException: The file is not a readable PDF.` | The document is bad. Retrying cannot help. | Quarantine it. |
| No error, ledger status `EXTRACTING` or `RECEIVED` | The function was killed while this message was in its batch, before the attempt could be written. Treat it like the first row. | Redrive with the others. |
| A mix, or "Timeout" on everything | You cannot tell yet: a timeout hides what would have happened next. | Fix the cause, redrive everything, and judge what comes back. |

The last row is what happened in the drill. All four messages said "Timeout" or nothing. After the redrive three completed, and the fourth failed three more times with `DocumentUnreadableException` and returned to the dead-letter queue: that one was the corrupt PDF.

## Actions

1. **Fix the cause first.** A redrive into a stage that still fails only burns three more deliveries per message and brings them all back.
2. **Redrive** the messages that can succeed. On the operator console press **Redrive ingest-dlq**, type `REDRIVE`, press **Redrive now**, and note the run id that is shown. From a terminal: `make lab-redrive QUEUE=ingest`, or `sh scripts/redrive-dlq.sh ingest [run id]`; both call `POST /api/admin/dead-letters/ingest/redrive` with the run id in the `Idempotency-Key` header.<br>A redrive is safe to repeat: the same run id a second time moves nothing and answers `"alreadyRun": true`. Each moved document gets a `Redrive` entry in its ledger with the run id and the operator's name.
3. **Quarantine** a document that cannot succeed. On the console press **Quarantine** on its row and give the reason. The file moves from `incoming/` to `quarantine/` in the bucket, its message leaves the dead-letter queue, and the ledger status becomes `QUARANTINED` with the reason and the operator's name.
4. Tell the uploader. The submission names the broker or forwarder; ask for a readable copy, which they upload as a new submission.
5. A single document whose message was lost, or that must run again from the start, is sent back with **Rerun** on the console (`POST /api/admin/documents/{id}/rerun`). Like a redrive it carries an `Idempotency-Key`: a double click or a retry after a timeout sends one message and writes one `Rerun` entry. The stages are protected by their own idempotency keys as well, so a rerun of a completed document creates nothing new.

Do not purge a dead-letter queue. Every message is a document somebody is waiting for.

## Verification

1. The operator console shows 0 messages in the dead-letter queue (`make lab-status`).
2. Each redriven document is `COMPLETED`: open **Attempts** on the console. The ledger reads, in order, the failed attempts, `Redrive`, then `Extract` and `Match` succeeded on delivery 1.
3. No invoice exists twice: the settlement desk lists each reference once. In the drill `INV-8841` was in the redriven batch, the redrive was requested three times with one run id, and the database held one `INV-8841`.
4. The alert returns to Normal at the next evaluation after the queue is empty. In the drill the redrive ran at 07:00:54 UTC and the alert was Normal at 07:01:33.

## Closing notes

- Write the incident in `docs/incidents/` with the document ids, the run id of each redrive and the reason of each quarantine. [INC-017](../incidents/INC-017-corrupt-pdf-in-dlq.md) is the worked example of this runbook.
- A quarantined file is kept, not deleted. Removing it from `quarantine/` is a separate decision for whoever owns the data.
- If a document came back after a redrive, as the corrupt PDF did, that is the classification doing its work, not a failed redrive.

Commands assume the local stack (`make up`) and are run from the repository root.
