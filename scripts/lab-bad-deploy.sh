#!/bin/sh
# Practice failure 6: bad deploy. The API answers 500 on its business routes while synthetic
# requests call it. Alert: api-5xx-rate-high. Runbook: RB-006.
#   scripts/lab-bad-deploy.sh [on|off]
. "$(dirname "$0")/lab-lib.sh"

enabled=$(lab_switch "${1:-on}")
lab_call POST /lab-api/failures/bad-deploy "{\"enabled\":$enabled}"
