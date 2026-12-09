#!/bin/sh
# One-shot bootstrap for the local AWS resources in LocalStack. Safe to run again.
# Phase 1 creates the documents bucket. Queues, tables, Lambdas, the state machine
# and the schedule are added here in later phases.
set -eu

BUCKET="${DOCUMENTS_BUCKET:-settledesk-documents}"

echo "bootstrap: endpoint ${AWS_ENDPOINT_URL}, region ${AWS_DEFAULT_REGION}"

if aws s3api head-bucket --bucket "$BUCKET" >/dev/null 2>&1; then
  echo "bootstrap: bucket $BUCKET already exists"
else
  aws s3api create-bucket --bucket "$BUCKET" \
    --create-bucket-configuration "LocationConstraint=${AWS_DEFAULT_REGION}" >/dev/null
  echo "bootstrap: created bucket $BUCKET"
fi

echo "bootstrap: done"
