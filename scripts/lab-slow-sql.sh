#!/bin/sh
# Practice failure 3: slow SQL. Every settlement read waits in SQL Server (default 2000 ms)
# while synthetic requests call the API. Alert: api-p95-latency-high. Runbook: RB-003.
#   scripts/lab-slow-sql.sh [on|off] [milliseconds]
. "$(dirname "$0")/lab-lib.sh"

enabled=$(lab_switch "${1:-on}")
milliseconds=$(lab_number "${2:-}" 2000)
lab_call POST /lab-api/failures/slow-sql "{\"enabled\":$enabled,\"milliseconds\":$milliseconds}"
