#!/bin/sh
# Shows what is switched on in the lab, the queue depths and both dead-letter queues.
. "$(dirname "$0")/lab-lib.sh"

echo "Lab state:"
lab_call GET /lab-api/state
echo "Queue depths:"
lab_call GET /api/admin/queues
echo "ingest-dlq:"
lab_call GET /api/admin/dead-letters/ingest
echo "match-dlq:"
lab_call GET /api/admin/dead-letters/match
