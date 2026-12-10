#!/bin/sh
# Back to green: every flag off, consumers running, dead-lettered documents quarantined and
# both dead-letter queues empty. Alerts resolve by themselves within their windows.
. "$(dirname "$0")/lab-lib.sh"

lab_call POST /lab-api/reset
