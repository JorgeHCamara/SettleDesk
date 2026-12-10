#!/bin/sh
# Practice failure 5: duplicate delivery. One document goes through the pipeline, then its match
# message is sent again N times (default 6). Alert: idempotency-rejections-spike. Runbook: RB-005.
#   scripts/lab-duplicate.sh [N]
. "$(dirname "$0")/lab-lib.sh"

count=$(lab_number "${1:-}" 6)
lab_call POST /lab-api/failures/duplicate "{\"count\":$count}"
