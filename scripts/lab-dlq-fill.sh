#!/bin/sh
# Fills ingest-dlq: uploads N corrupt PDFs (default 5, at most 50).
#   scripts/lab-dlq-fill.sh [N]
. "$(dirname "$0")/lab-lib.sh"

count=$(lab_number "${1:-}" 5)
lab_call POST /lab-api/failures/poison "{\"count\":$count}"
