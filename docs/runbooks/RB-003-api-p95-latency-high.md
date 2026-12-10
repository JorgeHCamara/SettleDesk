# RB-003: api-p95-latency-high

## Alert

| | |
|---|---|
| Name | `api-p95-latency-high` (Grafana, folder SettleDesk) |
| Severity | medium |
| Fires when | the 95th percentile of API request duration, over 5 minutes, has been above 1 s for 5 minutes. `/metrics` and the health routes are not counted. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |
| Practice failure | Lab page, **3. Slow SQL**, or `make lab-slow-sql` |

## Symptoms

- Pages that read from the database load slowly; the settlement desk and the invoice list are the first to show it.
- Nothing fails. Status codes stay 200, so `api-5xx-rate-high` stays quiet.
- The pipeline is not affected: uploads already accepted are extracted and matched at the usual speed, because the workers do not go through the API.

In the drill of 2026-12-10 every `GET /api/invoices` took about 2.01 s, the 95th percentile read 2.4 s, and the alert went pending 51 s after the delay was switched on and fired 5 minutes later.

## Dashboards to open

1. [API and edge](http://localhost:3000/d/settledesk-api/api-and-edge): **95th percentile duration** for the size of the problem, **Request duration** for which routes are slow, **Requests per second by route** for who is calling.
2. [Database](http://localhost:3000/d/settledesk-db/database): **95th percentile command duration**, **Command duration by client** and **Slowest statements, 95th percentile**.

## Loki queries

Requests slower than a second, with route and trace id:

```logql
{service="api"} |= "responded" | json | Elapsed > 1000
```

Database errors and timeouts seen by the API:

```logql
{service="api"} | level="Error" |~ "SqlException|timeout"
```

Whether a practice failure is on (it says so when it is switched):

```logql
{service="failure-injector"} |= "Practice failure"
```

## Classification

| What you see | It is |
|---|---|
| One or a few routes slow, and a statement on the Database dashboard slow at the same times | A slow query. In the drill the statement had no table in its summary and averaged 2.0 s, while every `SELECT` stayed near 1 ms: the time was a wait inside SQL Server, not the query itself. |
| Only `POST /api/submissions` slow | The upload path: S3 or DynamoDB (LocalStack locally). |
| Every route slow, database fast | The API container is short of CPU or memory. |
| Slow at Traefik, fast in the API (compare **Edge: 95th percentile duration by router** with **Request duration**) | Time spent before the API: Traefik, or the rate limit of 50 requests per second on `/api`. |

## Actions

1. Check the lab first: `make lab-status`. If `slowSqlMilliseconds` is above 0, this is the practice failure. Turn it off with `make lab-slow-sql-off` or on the Lab page.
2. Slow query: copy the statement from **Slowest statements**, run it against SQL Server with its plan, and add the missing index as an EF Core migration through a PR. Restarting the API is not a fix.
3. Upload path slow: `make ps`, then `docker compose logs localstack --since 10m`. Bring it back with `docker compose up -d localstack`.
4. Starved container: `docker stats --no-stream`. Give Docker more CPU or memory, or stop what else runs on the machine.

## Verification

1. A request is fast again: the Loki query for slow requests stops returning new lines.
2. **95th percentile duration** falls under 1 s. The rule looks at 5 minutes, so the alert returns to Normal about 5 minutes after the last slow request. In the drill the delay was switched off at 06:10:29 UTC and the alert was Normal at 06:14:55.

## Closing notes

- Record in the incident: the route, the statement, when it started, and what changed just before (a deploy, a data load, a new report).
- If a query was the cause, write the statement and the index into `docs/DECISIONS.md` next to the migration.
- Incident [INC-018](../incidents/INC-018-settlement-desk-slow-sql.md) is the worked example of this runbook.

Commands assume the local stack (`make up`) and are run from the repository root.
