# RB-003: api-p95-latency-high

| | |
|---|---|
| Alert | `api-p95-latency-high` (Grafana, folder SettleDesk) |
| Severity | medium |
| Fires when | the 95th percentile of API request duration is above 1 second over 5 minutes, for 5 minutes. Health checks and `/metrics` are excluded. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |

## What it means

One request in twenty takes longer than a second. The API does little work of its own, so the time is almost always spent waiting: on SQL Server, on S3 or DynamoDB during an upload, or for a thread because the container is short of CPU.

## Impact

Pages feel slow; uploads may time out in the browser. Nothing is lost: the pipeline behind the API does not depend on API speed.

## First look

1. Dashboard [API and edge](http://localhost:3000/d/settledesk-api/api-and-edge): **Request duration**, the `p95` line per route shows whether one route or all are slow.
2. Dashboard [Database](http://localhost:3000/d/settledesk-db/database): **Command duration by client** and **Slowest statements**.

## Diagnose

1. One route slow, and a statement on the Database dashboard slow at the same times: it is that query. Note the statement summary.
2. Only `POST /api/submissions` slow: the upload path. Check LocalStack (`make ps`, `docker compose logs localstack --since 10m`).
3. Every route slow, database fast: the container is starved. `docker stats --no-stream` shows CPU and memory per container.
4. Slow at Traefik but fast in the API (compare the two duration panels): the time is spent before the API; look at Traefik and at the rate limit (50 requests per second on `/api`).

## Fix

1. Slow query: reproduce it against SQL Server, add the missing index as an EF Core migration, and ship it. As a stopgap `docker compose restart api` clears a bad cached plan only by accident; do not count on it.
2. LocalStack or SQL Server unhealthy: `docker compose up -d localstack sqlserver` and wait for healthy.
3. Starved container: give Docker more CPU or memory, or stop what else is running on the machine.

## Verify

1. **95th percentile duration** on the API and edge dashboard is back under 1 s for 5 minutes and the alert returns to Normal.

## Afterwards

If a query was the cause, record the statement and the index in `docs/DECISIONS.md` next to the migration.

Commands assume the local stack (`make up`) and are run from the repository root.
`awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
