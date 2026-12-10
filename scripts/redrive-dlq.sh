#!/bin/sh
# Sends every message of a dead-letter queue back to its queue (RB-002). Fix the cause first.
#   scripts/redrive-dlq.sh ingest|match [run id]
# The run id is sent as the Idempotency-Key header and makes the redrive idempotent: the same
# id a second time moves nothing. Without one, a new id is made and printed. The script asks for the word REDRIVE unless CONFIRM=REDRIVE.
. "$(dirname "$0")/lab-lib.sh"

queue="${1:-}"
case "$queue" in
  ingest | match) ;;
  *) lab_fail "usage: redrive-dlq.sh ingest|match [run id]" ;;
esac
run_id="${2:-$(lab_uuid)}"

echo "$queue-dlq holds:"
lab_call GET "/api/admin/dead-letters/$queue"

confirm="${CONFIRM:-}"
if [ -z "$confirm" ]; then
  printf 'Type REDRIVE to send these messages back to %s-queue: ' "$queue"
  read -r confirm
fi
[ "$confirm" = "REDRIVE" ] || lab_fail "not confirmed, nothing was moved"

echo "Redrive run $run_id:"
lab_call POST "/api/admin/dead-letters/$queue/redrive" '{"confirm":"REDRIVE"}' "$run_id"
