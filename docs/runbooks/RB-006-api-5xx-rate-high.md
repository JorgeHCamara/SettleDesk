# RB-006: api-5xx-rate-high

## Alert

| | |
|---|---|
| Name | `api-5xx-rate-high` (Grafana, folder SettleDesk) |
| Severity | high |
| Fires when | more than 5 percent of API requests ended in a 5xx status over 5 minutes, for 2 minutes. |
| Rule | `obs/grafana/provisioning/alerting/rules.yml` |
| Practice failure | Lab page, **6. Bad deploy**, or `make lab-bad-deploy` |

## Symptoms

- Users see errors on the contracts, upload, deliveries and settlement pages.
- Sign-in may still work, and the health checks may still be green. In the drill of 2026-12-10 `GET /api/health/ready` answered 200 while 78 percent of requests were failing: readiness checks the dependencies, not the code that was broken.
- Documents already in the pipeline keep moving; the workers do not go through the API.

In the drill the share of 5xx reached 78 percent within 2.5 minutes, the alert went pending 82 s after the fault was switched on and fired 2 minutes later.

## Dashboards to open

1. [API and edge](http://localhost:3000/d/settledesk-api/api-and-edge): **5xx share**, **Responses by status code** and **API warnings and errors**.
2. The same dashboard, **Edge: requests by router and status**: 502 or 504 here with nothing in the API panels means the API is not answering at all.
3. [Database](http://localhost:3000/d/settledesk-db/database), **Database errors seen by the services**, if the exceptions name SQL Server.

## Loki queries

The exceptions, newest first:

```logql
{service="api"} | level="Error"
```

Which routes fail and how often:

```logql
sum by (RequestPath) (count_over_time({service="api"} |= "responded 5" | json [5m]))
```

The practice failure by name:

```logql
{service="api"} |= "LabFaultException"
```

## Classification

| What you see | It is |
|---|---|
| The same exception on every business route, dependencies healthy, started at one moment | A bad release or a bad setting. In the drill it was `SettleDesk.Api.LabFaultException` on `/api/invoices`, every request, from 06:10:38 UTC. |
| `SqlException`, or `/api/health/ready` names the database | SQL Server is down or refusing connections. |
| `AmazonS3Exception` or `AmazonDynamoDBException` | LocalStack (locally) or the AWS service. |
| One route only, same exception every time | A defect in that endpoint. |
| 502 or 504 at Traefik and nothing in the API log | The API container is down or restarting. |

## Actions

1. Check the lab first: `make lab-status`. If `apiFault` is true, this is the practice failure. Turn it off with `make lab-bad-deploy-off` or on the Lab page; the operator console and the Lab page keep working while it is on.
2. Bad release: go back to the last good one. Locally, check out the previous commit and run `docker compose up --build -d api`. In AWS the rollback is part of the deploy workflow (Phase 6).
3. Dependency down: `docker compose up -d sqlserver localstack`; the API reconnects on its own.
4. API container down: `docker compose up -d api`. If it stops again at start, `docker compose logs api --tail 50` names the missing setting or the failed migration.
5. Defect in one endpoint: write the test that reproduces the request, fix it, ship it through a PR.

## Verification

1. A request that failed now succeeds, for example the invoice list in the app.
2. **5xx share** returns to 0. The rule looks at 5 minutes, so the alert returns to Normal about 5 minutes after the last failed request. In the drill the fault was switched off at 06:14:31 UTC and the alert was Normal at 06:20:02.
3. `curl -s -o /dev/null -w "%{http_code}" http://localhost/api/health/ready` prints 200.

## Closing notes

- Write the incident in `docs/incidents/` with the first failing request, the cause and the fix.
- If the health checks stayed green while users saw errors, as in the drill, say so in the follow-ups: a readiness check cannot see a broken code path.
- Requests that failed are not retried by the system. Tell the people who were working at the time to repeat what they did.

Commands assume the local stack (`make up`) and are run from the repository root.
