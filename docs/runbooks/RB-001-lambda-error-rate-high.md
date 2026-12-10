# RB-001: lambda-error-rate-high

## Alert

| | |
|---|---|
| Name | `lambda-error-rate-high` (Grafana, folder SettleDesk) |
| Severity | high |
| Fires when | more than 20 percent of the deliveries of one stage (Extract or Match) failed over 10 minutes, for 2 minutes. The label `stage` says which one. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |
| Practice failure | Lab page, **2. Lambda timeout**, or `make lab-timeout` |

## Symptoms

- Uploaded documents stay at **Received** or **Extracting** (extract failing) or **Extracted** (match failing). No invoice appears for them, so nothing is wrongly settled.
- Each message is delivered up to three times. After the third failure it moves to the dead-letter queue and the document shows **Needs attention**; `ingest-dlq-not-empty` follows about 5 minutes later.
- A stage that is slow rather than broken shows the same alert: a delivery that runs out of time counts as failed.

In the drill of 2026-12-10 the extract stage was made to wait 35 s against a function timeout of 30 s (see the note at the end). Four documents failed three deliveries each between 06:50:03 and 06:54:03 UTC. The alert went Pending at the first evaluation and fired 2 minutes later with "100% of the deliveries of the Extract stage failed in the last 10 minutes".

## Dashboards to open

1. [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers): **Failure share, last 10 minutes** for the stage, **Stage duration** against the timeouts (10 s extract, 30 s match), **Worker log** for the exceptions.
2. [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): **Messages in dead-letter queues** and **Documents by ledger status**.
3. [Database](http://localhost:3000/d/settledesk-db/database) when the match stage is the one failing.

## Loki queries

Which documents fail, and on which delivery:

```logql
{service=~"worker-.+"} |= "failed on delivery"
```

Timeouts only. A delivery that ran out of time is logged with a `TaskCanceledException`:

```logql
{service=~"worker-.+"} |~ "TaskCanceledException"
```

Everything that happened to one document, across the API and both workers:

```logql
{service=~"api|worker-.+"} | documentId="<document id>"
```

A practice delay says so on every delivery:

```logql
{service=~"worker-.+"} |= "Practice failure"
```

## Classification

| What you see | It is |
|---|---|
| `TaskCanceledException`, the ledger error is "Timeout: the stage did not finish before the function's deadline.", stage duration at the timeout | The stage is too slow. This is the drill. Every document is affected, whatever its content. |
| `DocumentUnreadableException` or another exception that names the document, on one or two documents | The documents are bad. One corrupt PDF gives three failures and can fire this alert on a quiet system (67 percent in the drill: 3 failed deliveries, 1 good). Go to [RB-002](RB-002-ingest-dlq-not-empty.md). |
| `AmazonS3Exception` or `AmazonDynamoDBException` on many documents | LocalStack (locally) or the AWS service is unhealthy. |
| `SqlException` on the match stage | SQL Server. |
| Failures that started right after the images were rebuilt | A bad build of the function. |

A timeout hides other causes. In the drill the corrupt PDF also showed "Timeout" three times, because the delay came before the file was read. Its real error appeared only after the delay was removed.

## Actions

1. Check the lab first: `make lab-status`. If `extractDelaySeconds` is above 0, this is the practice failure. Turn it off with `make lab-timeout-off` or on the Lab page.
2. Too slow outside the lab: find what the stage waits for. Extract: the extraction provider (`Extraction:Provider`; the Claude provider calls an API, the deterministic one does not). Match: the Database dashboard. Fix that; raising the timeout comes last.
3. Dependency down: `docker compose up -d localstack sqlserver`. Messages still in the queues are retried on their own.
4. Bad build: fix the code, then `docker compose up --build bootstrap` redeploys both functions.
5. Messages that reached a dead-letter queue are not retried on their own. When the cause is fixed, follow [RB-002](RB-002-ingest-dlq-not-empty.md) to send them back.

## Verification

1. New deliveries succeed: `{service=~"worker-.+"} |= "failed on delivery"` stops returning new lines.
2. **Failure share** falls as failures leave the 10 minute window, and the alert returns to Normal about 10 minutes after the last failed delivery.
3. A document uploaded now reaches **Completed**.

## Closing notes

- Write the incident in `docs/incidents/`: which stage, how many documents, the exception, the fix. [INC-017](../incidents/INC-017-corrupt-pdf-in-dlq.md) is the worked example.
- A slow document costs the messages behind it in the same batch a delivery. The functions receive up to 5 messages per invocation. In the drill the first message used the whole 30 s, the function was killed, and the two messages behind it lost a delivery each without leaving a failed attempt in the ledger (one was left at `EXTRACTING`, one at `RECEIVED`). Since then a worker starts a message only with 3 s or more of the invocation left and otherwise hands it back untouched (the worker log says "not started"), so the kill and the half-written ledger no longer happen. The lost delivery remains: such documents can reach the dead-letter queue at `RECEIVED` with no error, and a redrive completes them.
- If the cause was a document the extractor should have handled, add it to the extractor tests.

The drill ran the two functions in the Lambda runtime emulator with a timeout of 30 s for both, because the emulator needed about 10 s for a cold start. The deployed extract function has 10 s; `make lab-timeout` uses a 15 s delay for that reason. The checks against the deployed functions are listed as not run in `docs/PROGRESS.md`.

Commands assume the local stack (`make up`) and are run from the repository root.
