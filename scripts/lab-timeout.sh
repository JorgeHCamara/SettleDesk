#!/bin/sh
# Practice failure 2: Lambda timeout. The extract stage waits longer (default 15 s) than the
# function may run (10 s). Alert: lambda-error-rate-high. Runbook: RB-001.
#   scripts/lab-timeout.sh [on|off] [seconds] [documents]
. "$(dirname "$0")/lab-lib.sh"

enabled=$(lab_switch "${1:-on}")
seconds=$(lab_number "${2:-}" 15)
documents=$(lab_number "${3:-}" 2)
lab_call POST /lab-api/failures/timeout "{\"enabled\":$enabled,\"seconds\":$seconds,\"documents\":$documents}"
