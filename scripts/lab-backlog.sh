#!/bin/sh
# Practice failure 4: queue backlog. Pauses the consumer of ingest-queue and uploads documents
# (default 5) that wait behind it. Alert: queue-oldest-message-age-high. Runbook: RB-004.
#   scripts/lab-backlog.sh [on|off] [documents]
. "$(dirname "$0")/lab-lib.sh"

enabled=$(lab_switch "${1:-on}")
documents=$(lab_number "${2:-}" 5)
lab_call POST /lab-api/failures/backlog "{\"enabled\":$enabled,\"documents\":$documents}"
