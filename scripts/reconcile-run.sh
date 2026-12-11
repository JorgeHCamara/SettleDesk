#!/bin/sh
# Starts the reconciliation state machine now, as the operator, and lists the reports.
#   scripts/reconcile-run.sh [run id]
# The run id is sent as the Idempotency-Key header: the same id a second time starts nothing.
# Without one, a new id is made and printed. The nightly schedule runs the same state machine.
. "$(dirname "$0")/lab-lib.sh"

run_id="${1:-$(lab_uuid)}"

echo "Reconciliation run manual-$run_id:"
lab_call POST "/api/admin/reconciliation/run" '{}' "$run_id"

# The two steps take a few seconds; a cold function start takes longer.
wait_seconds="${RECONCILE_WAIT_SECONDS:-20}"
echo "Waiting ${wait_seconds}s for the state machine, then the latest reports:"
sleep "$wait_seconds"
lab_call GET "/api/reconciliation/reports"
