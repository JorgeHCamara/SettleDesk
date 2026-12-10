# INC-018: settlement desk slow, every invoice read took 2 seconds

| | |
|---|---|
| Ticket | INC-018 |
| Type | Incident, practice (lab drill, local stack, invented data) |
| Opened | 2026-12-10 06:09 UTC, by alert `api-p95-latency-high` |
| Closed | 2026-12-10 06:15 UTC |
| Severity | Medium |
| Service | SettleDesk API, settlement reads |
| Handled by | Ana Ribeiro, operator on shift |
| Runbook | [RB-003](../runbooks/RB-003-api-p95-latency-high.md) |
| Status | Resolved |

Every figure below was read from the running stack during the drill: the lab log, the Grafana rule states, Alertmanager, Prometheus and Loki.

## Summary

For 6 minutes and 28 seconds every request to `GET /api/invoices`, the list behind the settlement desk, took about 2.01 s instead of a few milliseconds. Nothing failed and no data was wrong. The cause was a delay switched on in the lab (practice failure 3, slow SQL), which makes SQL Server wait before each settlement read. Switching it off ended the incident.

## Impact

- Analysts opening the settlement desk waited about 2 s for the invoice list. In the drill the only caller was the lab's traffic generator, signed in with the operator account; no analyst was at the desk.
- No request failed: every slow request answered 200. `api-5xx-rate-high` did not fire because of this failure.
- The pipeline was not affected. A packing list uploaded at 06:06:02 during the slow period was extracted at 06:06:06 and matched at 06:06:12.
- No data was changed. The delay is on reads only.

## Timeline (UTC, 2026-12-10)

| Time | Event |
|---|---|
| 06:04:01 | Slow SQL switched on with `scripts/lab-slow-sql.sh` (2000 ms). The traffic generator starts calling `GET /api/invoices`. |
| 06:04:52 | Grafana rule `api-p95-latency-high` goes Pending: the 95th percentile over 5 minutes is above 1 s. |
| 06:09:57 | The rule goes Firing after 5 minutes above the threshold. |
| 06:10:17 | Alertmanager shows the alert active (starts at 06:09:50, severity medium): "The 95th percentile of API request duration has been 2.429s for 5 minutes (threshold 1 s)." |
| 06:10 | Ana opens RB-003. Prometheus, the source of the API and edge dashboard: the 95th percentile is 2.425 s, and one route carries it, `/api/invoices` at 2.436 s. The lab state shows the slow SQL failure on. |
| 06:10:29 | Slow SQL switched off with `scripts/lab-slow-sql.sh off`. |
| 06:14:55 | The rule returns to Normal, once the slow requests have left the 5 minute window. |
| 06:15:14 | Alertmanager no longer lists the alert. Incident closed. |
| 06:15 | Evidence collected after the fix. Loki: the last slow requests answered 200 in 2009.8 ms, 2010.5 ms and 2010.6 ms. Prometheus, over the last 15 minutes: one statement without a table name averaged 2.005 s per execution, while the `SELECT` on invoices and discrepancies averaged 0.0012 s. The time was a wait inside SQL Server, not the query. |

## Detection

The alert detected it. It went Pending 51 seconds after the delay started and fired 5 minutes later, which is the `for: 5m` of the rule. From the first slow request to a page in Alertmanager took 6 minutes 16 seconds. Nobody reported it first; in production an analyst would have noticed sooner than the alert.

## Root cause

The lab flag `slowSqlMilliseconds` was set to 2000 in the lab flag table (`settledesk-lab`). With that flag the settlement read store runs `WAITFOR DELAY` in SQL Server before its query (ADR-0041). The query itself, its plan and the indexes were unchanged, which is why the Database dashboard showed the `SELECT` statements at their usual speed next to one statement without a table name taking 2 s.

The same picture in production would be a statement waiting on something other than its own work: a lock held by another session, or a wait for I/O.

## Resolution

The flag was switched off. No restart was needed: the API reads the flags again within 2 seconds. The next requests were fast and the alert cleared when the 5 minute window no longer held slow requests, 4 minutes 26 seconds after the fix.

## What went well

- The alert fired inside its window and its text named the measured value.
- The dashboards separated "the API is slow" from "one statement waits in the database" in two panels.
- The runbook's first action, checking the lab state, found the cause in one command.

## What did not go well

- During this drill Alertmanager dropped two other alerts that were still firing in Grafana (`lambda-error-rate-high` and `idempotency-rejections-spike`, both gone from Alertmanager at 06:13:19 while Grafana showed them firing until 06:16:11 and 06:17:09). Grafana was resending firing alerts only every hour, and Alertmanager expires an alert that is not resent within about 5 minutes.
- RB-003 said to "see the Database dashboard" without saying which panel shows a wait as opposed to a slow query.

## Follow-ups

| # | Action | Owner | Status |
|---|---|---|---|
| 1 | Resend firing alerts from Grafana to Alertmanager every 2 minutes (`obs/grafana/provisioning/alerting/policies.yml`), so an alert stays listed for as long as it fires. | Ana | Done in the Phase 5 PR; checked in the INC-017 drill. |
| 2 | Rewrite RB-003 with the classification table and the panels used here. | Ana | Done in the Phase 5 PR. |
| 3 | The alert needs 5 minutes above 1 s before it fires. Decide with the analysts whether 6 minutes to detection is acceptable for the settlement desk, or whether the rule should use a shorter window. | Marcus | Open |
