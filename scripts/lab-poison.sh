#!/bin/sh
# Practice failure 1: a poison message. Uploads one corrupt PDF; extraction fails three times
# and the message lands in ingest-dlq. Alert: ingest-dlq-not-empty. Runbook: RB-002.
. "$(dirname "$0")/lab-lib.sh"

lab_call POST /lab-api/failures/poison '{"count":1}'
