# RB-006: api-5xx-rate-high

| | |
|---|---|
| Alert | `api-5xx-rate-high` (Grafana, folder SettleDesk) |
| Severity | high |
| Fires when | more than 5 percent of API responses over 5 minutes are 5xx, for 2 minutes. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |

## What it means

The API is failing requests it accepted. A 5xx is always the server side: an unhandled exception, or a dependency (SQL Server, S3, DynamoDB) that is down or refusing connections. `/health/ready` checks the same dependencies, so a failing readiness check and this alert usually arrive together.

## Impact

Users see errors on sign-in, upload or the settlement desk. Documents already in the pipeline keep moving; the workers do not go through the API.

## First look

1. Dashboard [API and edge](http://localhost:3000/d/settledesk-api/api-and-edge): **Responses by status code** and **API warnings and errors**.
2. `curl -s http://localhost/api/health/ready` names the dependency that is failing.
3. `make ps`: is every service healthy?

## Diagnose

1. Read the exception in **API warnings and errors**. Each line carries a `traceId`; with `make up-tracing` the link on the line opens the trace.
2. `SqlException`, or readiness reports the database: SQL Server. `docker compose logs sqlserver --since 10m`.
3. S3 or DynamoDB exception: LocalStack. `docker compose logs localstack --since 10m`.
4. One route only, same exception every time, dependencies healthy: a defect in that endpoint. Note the route and the stack trace.
5. 502 or 504 at Traefik with nothing in the API log: the API container is down or restarting. `docker compose logs api --tail 50`.

## Fix

1. Dependency down: `docker compose up -d sqlserver localstack`; the API reconnects on its own.
2. API container crashed: `docker compose up -d api`. If it crashes again at start, the log names the missing setting or the failed migration (`docker compose up db-migrate`).
3. Defect: fix it with a test that reproduces the request, and ship the fix through a PR.

## Verify

1. **5xx share** is back to 0 and `curl -s -o /dev/null -w "%{http_code}" http://localhost/api/health/ready` prints 200; the alert returns to Normal.

## Afterwards

Write the incident in `docs/incidents/` with the first failing request, the cause and the fix.

Commands assume the local stack (`make up`) and are run from the repository root.
`awslocal` is the AWS CLI inside the LocalStack container, already pointed at it.
