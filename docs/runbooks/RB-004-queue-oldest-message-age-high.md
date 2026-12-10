# RB-004: queue-oldest-message-age-high

## Alert

| | |
|---|---|
| Name | `queue-oldest-message-age-high` (Grafana, folder SettleDesk) |
| Severity | medium |
| Fires when | the oldest unfinished document of a queue has waited more than 300 s, for 2 minutes. The label `queue` says which queue. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |
| Practice failure | Lab page, **4. Queue backlog**, or `make lab-backlog` |

The age is read from the ledger, because SQS has no "oldest message" figure (ADR-0033): for `ingest-queue` it is the oldest document still `RECEIVED` or `EXTRACTING`, for `match-queue` the oldest still `EXTRACTED` or `MATCHING`.

## Symptoms

- Uploaded documents stay at **Received** (ingest) or **Extracted** (match) on the upload page. No invoice appears on the settlement desk for them.
- Nothing fails and nothing is lost: SQS keeps the messages for 4 days.
- The operator console shows messages **Waiting** on the queue and 0 **In flight**.

In the drill of 2026-12-10 the consumer of `ingest-queue` was paused at 06:20:12 UTC and 5 documents were uploaded. The alert went pending at 06:26:06, when the oldest had waited just over 5 minutes, and fired at 06:28:01 with "waiting for ingest-queue for 7m 26s".

## Dashboards to open

1. [Ingest pipeline](http://localhost:3000/d/settledesk-ingest/ingest-pipeline): **Queue depth**, **Oldest unfinished document** and **Deliveries per stage, last 5 minutes**.
2. [Lambda workers](http://localhost:3000/d/settledesk-workers/lambda-workers): **Execution environments reporting** shows whether each function has run recently, **Failure share, last 10 minutes** whether it runs and fails.

## Loki queries

Is the worker doing anything at all?

```logql
{service=~"worker-.+"}
```

Is it running and failing?

```logql
{service=~"worker-.+"} | level="Error"
```

Did somebody pause the consumer on purpose?

```logql
{service="failure-injector"} |= "backlog"
```

## Classification

| What you see | It is |
|---|---|
| Messages waiting, 0 in flight, no worker log lines | The function is not being invoked: its event source mapping is disabled or missing. This is the drill: the worker log was silent from the pause until the resume. |
| No mappings and no functions | The bootstrap did not finish. |
| Messages in flight, errors in the worker log | The worker runs and fails. Continue with [RB-001](RB-001-lambda-error-rate-high.md); the messages will reach the dead-letter queue ([RB-002](RB-002-ingest-dlq-not-empty.md)). |
| Queue depth 0 but the age keeps growing | The message never reached the queue (the S3 notification is missing), or the ledger item is stale. |
| Queue deep, worker busy and healthy | More work than the worker can do: a real backlog. It drains by itself; watch the trend. |

## Actions

1. Check the lab first: `make lab-status`. A consumer with `"enabled":false` was paused. Resume it with `make lab-backlog-off` or on the Lab page.
2. Mapping disabled outside the lab: list the mappings and enable the one that is off.<br>`docker compose exec localstack awslocal lambda list-event-source-mappings --query "EventSourceMappings[].[UUID,EventSourceArn,State]"`<br>`docker compose exec localstack awslocal lambda update-event-source-mapping --uuid <UUID> --enabled`
3. Bootstrap incomplete, mapping or notification missing: `docker compose up bootstrap` is safe to run again; it creates only what is missing. `docker compose logs bootstrap` ends with the step that failed.
4. S3 notification missing: `docker compose exec localstack awslocal s3api get-bucket-notification-configuration --bucket settledesk-documents` must list `ingest-queue`. Running the bootstrap again restores it. Documents uploaded while it was missing have no message: rerun each one from the operator console (**Rerun**), which sends a new message.

Do not redrive or purge anything for this alert. The messages are in the main queue and will be processed in order once the consumer runs.

## Verification

1. **Queue depth** falls to 0 and **Oldest unfinished document** returns to 0. In the drill the consumer resumed at 06:28:38 and the 5 documents were extracted by 06:29:45, about 70 s.
2. The documents reach **Completed**. On the operator console, **Attempts** for one of them shows one `Extract` and one `Match` attempt, both on delivery 1: waiting in a queue uses up no delivery.
3. The alert returns to Normal at the next evaluation after the age is back under 300 s.

## Closing notes

- Record how long documents waited and how many; that is the impact.
- If the consumer was disabled by a person or a deploy, say who and why in the incident. If nobody did it, treat it as unexplained and keep the mapping's `StateTransitionReason`.
- If messages were lost before the queue, write the incident in `docs/incidents/`: a queue that silently loses work is the failure this system exists to prevent.

Commands assume the local stack (`make up`) and are run from the repository root. `awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
