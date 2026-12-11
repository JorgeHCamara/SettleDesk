# INC-017: four documents dead-lettered, one of them a corrupt PDF

| | |
|---|---|
| Ticket | INC-017 |
| Type | Incident, practice (lab drill, local stack, invented data) |
| Opened | 2026-12-10 06:57 UTC, by alert `lambda-error-rate-high` |
| Closed | 2026-12-10 07:05 UTC |
| Severity | High |
| Service | SettleDesk ingest pipeline, extract stage |
| Handled by | Ana Ribeiro, operator on shift |
| Runbooks | [RB-001](../runbooks/RB-001-lambda-error-rate-high.md), then [RB-002](../runbooks/RB-002-ingest-dlq-not-empty.md) |
| Status | Resolved |

Every figure below was read from the running stack during the drill: the lab log, the ledger through the operator API, the Grafana rule states, Alertmanager, Loki, the bucket and the database.

## Summary

The extract stage stopped finishing in time. Four documents failed three deliveries each and moved to `ingest-dlq`: the three documents of Priya Nair's submission for contract CTR-1042 (bill of lading, commercial invoice INV-8841, packing list) and one corrupt PDF. All four showed the same error, a timeout, so the corrupt file could not be told apart from the good ones.

Ana removed the cause of the timeout and redrove the queue. The three good documents completed in 44 seconds. The corrupt PDF failed three more times, now with its real error, came back to the dead-letter queue and was quarantined. INV-8841 exists once.

## Impact

- 3 business documents of 1 submission were delayed. Uploaded at 06:49:40, completed at 07:01:38: 11 minutes 58 seconds instead of the usual few seconds.
- 1 corrupt document was never going to be processed. It is quarantined and the uploader has to send a readable copy.
- No invoice was created twice and none was lost. The database holds one `INV-8841` (CAD 288,000.00, 400 tonne, contract CTR-1042, status Matched).
- The settlement desk showed nothing for CTR-1042 during those 12 minutes.

## Timeline (UTC, 2026-12-10)

| Time | Event |
|---|---|
| 06:49:23 | Practice failure "Lambda timeout" switched on: the extract stage waits 35 s per document. The function may run 30 s in this drill. |
| 06:49:29 | A corrupt PDF (95 bytes) is placed in the bucket by `scripts/lab-poison.sh`. Document `01a25eb6-d169-76e5-b91e-9a4aae5df3e2`. |
| 06:49:40 | Priya uploads the three CTR-1042 documents. Submission `01a25eb6-fc2d-72c3-9040-0771a3ec2db0`. |
| 06:50:03 | First failed delivery: the corrupt PDF, "Timeout: the stage did not finish before the function's deadline." |
| 06:50:57 | The three CTR-1042 messages are delivered in one batch. The first is cancelled at the deadline and recorded as a timeout at 06:50:56; a second later the function is killed with the second message in flight. All three lose delivery 1. |
| 06:51:40 to 06:54:03 | Deliveries 2 and 3 fail the same way. By 06:54:03 all four messages are in `ingest-dlq`. |
| 06:54:43 | Grafana finishes starting (the stack had just been created; see "What did not go well"). |
| 06:55:26 | `lambda-error-rate-high`, `ingest-dlq-not-empty` and `queue-oldest-message-age-high` go Pending at the first evaluation. |
| 06:57:23 | `lambda-error-rate-high` fires. Alertmanager 06:57:43: "100% of the deliveries of the Extract stage failed in the last 10 minutes." Ana opens RB-001. |
| 06:57:43 | `queue-oldest-message-age-high` fires (two of the documents never finished an attempt and count as waiting). |
| 07:00:36 | `ingest-dlq-not-empty` fires: "4 message(s) have been in ingest-dlq for 5 minutes." Alertmanager marks `queue-oldest-message-age-high` as suppressed by it. Ana continues with RB-002. |
| 07:00 | Operator console: 4 messages. Two show `NEEDS_ATTENTION` with the timeout error, one shows `EXTRACTING` and one `RECEIVED` with no error. `make lab-status` shows `extractDelaySeconds: 35`. |
| 07:00:53 | Cause removed: `scripts/lab-timeout.sh off`. |
| 07:00:54 | Redrive of `ingest-dlq`, run `7d1c0a52-3b7e-4c1f-9a60-0d17e5f2a017`: `"moved": 4`. |
| 07:00:56 | The same redrive requested again with the same run id: `"moved": 0, "alreadyRun": true`. |
| 07:01:00 | The corrupt PDF fails delivery 1 with "DocumentUnreadableException: The file is not a readable PDF." |
| 07:01:15 to 07:01:38 | The three CTR-1042 documents are extracted and matched on delivery 1. All three `COMPLETED`. |
| 07:01:33 | `ingest-dlq-not-empty` returns to Normal. |
| 07:03:11 | The corrupt PDF fails delivery 3 and returns to `ingest-dlq`, now with its real error as the last error on the console. |
| 07:03:28 | `queue-oldest-message-age-high` returns to Normal. |
| 07:04:31 | Ana quarantines the corrupt PDF with the reason "INC-017: not a readable PDF, the broker is asked for a new copy." The file moves to `quarantine/01a25eb6-d169-7892-8c79-333352d1c450/01a25eb6-d169-76e5-b91e-9a4aae5df3e2.pdf`; ledger status `QUARANTINED`. |
| 07:04:39 to 07:04:50 | Verification: all four queues at 0, the database holds one `INV-8841`. A third request with the same run id again moves nothing. Incident closed. |

## Detection

`lambda-error-rate-high` detected it 7 minutes 20 seconds after the first failed delivery. That is longer than the rule needs (2 minutes above 20 percent): Grafana was still starting for the first 4 minutes 40 seconds of the incident, because the drill began right after the stack was created. Measured from Grafana's first evaluation, the alert fired after 1 minute 57 seconds and the dead-letter alert after 5 minutes 10 seconds.

## Root cause

Two causes, one behind the other.

1. **The stage was slower than its time limit.** The lab flag `extractDelaySeconds` was 35 and the function timeout 30 s. The worker cancels a stage shortly before the function would be killed and records the delivery as failed with "Timeout" (ADR-0040). Three failed deliveries move a message to the dead-letter queue. This affected every document, good or bad.
2. **One file was not a PDF.** `01a25eb6-d169-…` is 95 bytes and cannot be read. While the first cause was present it failed with the same timeout as the others, because the delay comes before the file is opened. Only after the redrive did it show `DocumentUnreadableException` on three deliveries.

## Resolution

1. The delay was switched off. No deploy or restart was needed.
2. `ingest-dlq` was redriven once. The three good documents completed; their ledgers read, in order: the failed attempts, `Redrive run 7d1c0a52-… by Ana Ribeiro: ingest-dlq to ingest-queue.`, `Extract` succeeded on delivery 1, `Match` succeeded on delivery 1.
3. The corrupt PDF was quarantined when it came back. Its ledger holds the whole story: 3 timeouts, the redrive, 3 `DocumentUnreadableException`, and the quarantine with Ana's name and reason.

## What went well

- The redrive was requested three times with one run id and moved the messages once. No document was processed twice and `INV-8841` exists once.
- The ledger showed what had happened to each document without reading logs, including who redrove and who quarantined.
- The second pass through the stage sorted the documents by itself: what could succeed did, what could not came back with a clear error.

## What did not go well

- **Two documents had no failed attempt in the ledger.** The functions receive up to 5 messages per invocation. The first message of the batch used the whole time limit, the function was killed, and the two messages behind it lost a delivery three times without any record: one was left at `EXTRACTING`, one at `RECEIVED`. They still reached the dead-letter queue and the redrive completed them, but the console showed them without an error.
- **The timeout hid the corrupt file.** With "Timeout" on every message the classification step of RB-002 could not separate the bad document before the redrive.
- **Grafana took 6 minutes to start** on a new volume in this run (container started 06:48:41, listening 06:54:41), and nothing is evaluated until it is up.

## Follow-ups

| # | Action | Owner | Status |
|---|---|---|---|
| 1 | RB-002: add the cases "no error, status `EXTRACTING` or `RECEIVED`" and "Timeout on everything: redrive and judge what comes back". | Ana | Done in the Phase 5 PR. |
| 2 | Extract and match functions: stop taking the next message of a batch when too little time is left, and report it back to the queue, so one slow document cannot get the function killed with others in flight. | Engineering | Done in the Phase 5 PR after the drill (`InvocationBudget`): a message is started only with 3 s or more of the invocation left. Covered by tests; the drill was not repeated with it. |
| 3 | Shorten Grafana's start on a new volume, or document the wait in the README, so the first minutes after `make up` are not blind. | Engineering | Open |
| 4 | Ask Northshore Grain Brokerage for a readable copy of the quarantined file. In the drill the file came from the lab script, so there is nobody to ask. | Ana | Not applicable to the drill |
| 5 | Decide whether a document left at `EXTRACTING` with its message in a dead-letter queue should be shown as **Needs attention** on the upload page. | Marcus | Open |

## Note on the drill environment

The two functions ran in the Lambda runtime emulator, fed by a stand-in for the SQS event source mapping, with a timeout of 30 s each. The deployed extract function has 10 s. The pinned LocalStack image needs an auth token that was not available, so the functions were not deployed inside LocalStack for this drill; `docs/PROGRESS.md` lists what was not run because of that.
