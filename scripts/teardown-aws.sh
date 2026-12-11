#!/bin/sh
# Removes the SettleDesk deployment from AWS so that nothing billable is left.
#
#   scripts/teardown-aws.sh                 asks you to type TEARDOWN
#   scripts/teardown-aws.sh --yes TEARDOWN  no question (for a terminal you trust)
#
# Steps:
#   1. empty the documents bucket and the web bucket (every version and delete marker),
#   2. terraform destroy in infra/aws,
#   3. delete log groups that are left under the name prefix,
#   4. list what still carries the tag Project=SettleDesk, so you can check the result.
#
# It needs the AWS CLI v2 with credentials for the account, and either a terraform
# binary (1.17.x) or Docker (the pinned hashicorp/terraform image is used then).
#
# Environment:
#   NAME_PREFIX          resource name prefix                    (default settledesk)
#   AWS_REGION           Region of the deployment                (default ca-central-1)
#   TF_STATE_BUCKET      set it when the stack was deployed by the workflow: the state
#                        is then in this S3 bucket (output of infra/aws/bootstrap-oidc).
#                        Unset means local state in infra/aws.
#   TF_STATE_KEY         state object key                        (default <prefix>/terraform.tfstate)
#   TF_VAR_budget_email  the address used at deploy time. Any address works for a destroy.
#
# The bootstrap resources (OIDC provider, deploy role, state bucket) are not touched:
# see infra/aws/bootstrap-oidc/README.md to remove them.
set -eu

CONFIRMATION_WORD="TEARDOWN"
TERRAFORM_IMAGE="hashicorp/terraform:1.17.3"

NAME_PREFIX="${NAME_PREFIX:-settledesk}"
AWS_REGION="${AWS_REGION:-ca-central-1}"
TF_STATE_BUCKET="${TF_STATE_BUCKET:-}"
TF_STATE_KEY="${TF_STATE_KEY:-${NAME_PREFIX}/terraform.tfstate}"
export AWS_REGION
export AWS_DEFAULT_REGION="$AWS_REGION"
export TF_VAR_budget_email="${TF_VAR_budget_email:-teardown@example.invalid}"
export TF_VAR_name_prefix="$NAME_PREFIX"
export TF_VAR_aws_region="$AWS_REGION"

REPO_ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
TF_DIR="$REPO_ROOT/infra/aws"
OVERRIDE_FILE="$TF_DIR/backend_override.tf"
WORK_FILE=""

log() { echo "teardown: $*"; }
fail() { echo "teardown: $*" >&2; exit 1; }

usage() {
  sed -n '2,25p' "$0" | sed 's/^# \{0,1\}//'
}

cleanup() {
  if [ -n "$WORK_FILE" ] && [ -f "$WORK_FILE" ]; then rm -f "$WORK_FILE"; fi
  if [ -n "$TF_STATE_BUCKET" ] && [ -f "$OVERRIDE_FILE" ]; then rm -f "$OVERRIDE_FILE"; fi
}
trap cleanup EXIT
trap 'exit 130' INT TERM

# --- 0. Confirmation: nothing below runs without the word -------------------------

answer=""
while [ $# -gt 0 ]; do
  case "$1" in
    --yes)
      [ $# -ge 2 ] || fail "--yes needs the confirmation word: --yes $CONFIRMATION_WORD"
      answer="$2"
      shift 2
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      fail "unknown argument '$1' (try --help)"
      ;;
  esac
done

if [ -z "$answer" ]; then
  echo "This destroys the SettleDesk deployment '${NAME_PREFIX}' in ${AWS_REGION}:"
  echo "every document, the database, the queues, the functions and the web site."
  echo "It cannot be undone."
  printf 'Type %s to continue: ' "$CONFIRMATION_WORD"
  read -r answer || answer=""
fi

if [ "$answer" != "$CONFIRMATION_WORD" ]; then
  fail "not confirmed (expected the word $CONFIRMATION_WORD). Nothing was changed."
fi

# --- Tools ---------------------------------------------------------------------------

command -v aws >/dev/null 2>&1 || fail "the AWS CLI is required"
aws sts get-caller-identity --query Account --output text >/dev/null 2>&1 \
  || fail "no valid AWS credentials (aws sts get-caller-identity failed)"
ACCOUNT_ID=$(aws sts get-caller-identity --query Account --output text)
log "account ${ACCOUNT_ID}, region ${AWS_REGION}, prefix ${NAME_PREFIX}"

# tf <arguments...>: terraform in infra/aws, from the PATH or from the pinned image.
tf() {
  if command -v terraform >/dev/null 2>&1; then
    (cd "$TF_DIR" && terraform "$@")
  elif command -v docker >/dev/null 2>&1; then
    MSYS_NO_PATHCONV=1 docker run --rm -i \
      -v "$REPO_ROOT:/work" -w /work/infra/aws \
      -v "${HOME}/.aws:/root/.aws:ro" \
      -e AWS_ACCESS_KEY_ID -e AWS_SECRET_ACCESS_KEY -e AWS_SESSION_TOKEN \
      -e AWS_PROFILE -e AWS_REGION -e AWS_DEFAULT_REGION \
      -e TF_VAR_budget_email -e TF_VAR_name_prefix -e TF_VAR_aws_region \
      "$TERRAFORM_IMAGE" "$@"
  else
    fail "terraform or docker is required"
  fi
}

# The plan that a destroy makes still reads the Lambda packages.
for package in api extract match reconcile; do
  [ -f "$REPO_ROOT/artifacts/lambda/${package}.zip" ] \
    || fail "artifacts/lambda/${package}.zip is missing. Build the packages first (any zip with that name is enough for a destroy)."
done

if [ -n "$TF_STATE_BUCKET" ]; then
  log "using the state in s3://${TF_STATE_BUCKET}/${TF_STATE_KEY}"
  cat > "$OVERRIDE_FILE" <<EOF
terraform {
  backend "s3" {
    bucket       = "${TF_STATE_BUCKET}"
    key          = "${TF_STATE_KEY}"
    region       = "${AWS_REGION}"
    encrypt      = true
    use_lockfile = true
  }
}
EOF
  tf init -input=false -reconfigure
else
  log "using the local state in infra/aws"
  tf init -input=false
fi

# --- 1. Empty the buckets ----------------------------------------------------------

# empty_bucket <bucket>: deletes every object, every version and every delete marker.
empty_bucket() {
  bucket="$1"
  if ! aws s3api head-bucket --bucket "$bucket" >/dev/null 2>&1; then
    log "bucket $bucket does not exist (already gone)"
    return 0
  fi
  log "emptying s3://$bucket"
  aws s3 rm "s3://$bucket" --recursive --only-show-errors
  WORK_FILE=$(mktemp)
  while :; do
    aws s3api list-object-versions --bucket "$bucket" --max-items 500 --output json \
      --query '{Objects: [(Versions || `[]`), (DeleteMarkers || `[]`)][].{Key: Key, VersionId: VersionId}, Quiet: `true`}' \
      > "$WORK_FILE"
    if ! grep -q '"Key"' "$WORK_FILE"; then
      break
    fi
    aws s3api delete-objects --bucket "$bucket" --delete "file://$WORK_FILE" >/dev/null
  done
  rm -f "$WORK_FILE"
  WORK_FILE=""
}

# bucket_names: the two bucket names, from the Terraform outputs or else by name prefix.
bucket_names() {
  documents=$(tf output -raw documents_bucket 2>/dev/null || true)
  web=$(tf output -raw web_bucket 2>/dev/null || true)
  case "$documents" in "${NAME_PREFIX}-documents-"*) echo "$documents" ;; esac
  case "$web" in "${NAME_PREFIX}-web-"*) echo "$web" ;; esac
  aws s3api list-buckets --output text \
    --query "Buckets[?starts_with(Name, '${NAME_PREFIX}-documents-') || starts_with(Name, '${NAME_PREFIX}-web-')].Name" \
    | tr '\t' '\n'
}

for bucket in $(bucket_names | sort -u); do
  [ -n "$bucket" ] && empty_bucket "$bucket"
done

# --- 2. Destroy ----------------------------------------------------------------------

log "terraform destroy (this takes a while: CloudFront is slow to remove)"
tf destroy -input=false -auto-approve

# --- 3. Leftover log groups ----------------------------------------------------------

# delete_log_groups <region> <name prefix>
delete_log_groups() {
  groups=$(aws logs describe-log-groups --region "$1" --log-group-name-prefix "$2" \
    --query 'logGroups[].logGroupName' --output text 2>/dev/null | tr '\t' '\n')
  for group in $groups; do
    case "$group" in
      "$2"*)
        log "deleting log group $group ($1)"
        aws logs delete-log-group --region "$1" --log-group-name "$group"
        ;;
    esac
  done
}

delete_log_groups "$AWS_REGION" "/aws/lambda/${NAME_PREFIX}-"
delete_log_groups "$AWS_REGION" "/aws/vendedlogs/states/${NAME_PREFIX}-"
# CloudFront Functions write their logs in us-east-1.
delete_log_groups us-east-1 "/aws/cloudfront/function/${NAME_PREFIX}-"

# --- 4. What is left -----------------------------------------------------------------

# list_tagged <region>
list_tagged() {
  aws resourcegroupstaggingapi get-resources --region "$1" \
    --tag-filters Key=Project,Values=SettleDesk \
    --query 'ResourceTagMappingList[].ResourceARN' --output text | tr '\t' '\n' | sed '/^$/d'
}

echo
log "resources that still carry the tag Project=SettleDesk:"
remaining=$( { list_tagged "$AWS_REGION"; list_tagged us-east-1; } | sort -u)
if [ -z "$remaining" ]; then
  echo "  (none)"
else
  echo "$remaining" | sed 's/^/  /'
fi

cat <<EOF

Read the list:
  - The deploy role, its two policies and the state bucket (${NAME_PREFIX}-github-deploy*,
    ${NAME_PREFIX}-tfstate-*) come from infra/aws/bootstrap-oidc and are expected. They cost
    nothing, except a few cents for the state bucket. Remove them with the steps in
    infra/aws/bootstrap-oidc/README.md.
  - The tagging API can show a deleted resource for some time. Check again later.
  - Anything else: delete it by hand, then open Billing > Bills the next day and confirm
    that no SettleDesk service is still charging.
EOF
