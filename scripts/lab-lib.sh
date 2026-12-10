#!/bin/sh
# Shared by the lab-*.sh scripts. Signs in as the operator (Ana) and calls the lab and the
# admin endpoints through Traefik. Needs curl. Practice failures only exist in the local stack.
#
#   SETTLEDESK_URL        where the stack answers           (default http://localhost)
#   LAB_OPERATOR_EMAIL    who signs in                      (default ana@settledesk.test)
#   SEED_USER_PASSWORD    the demo password of seeded users (default: the one in .env.example)
set -eu

SETTLEDESK_URL="${SETTLEDESK_URL:-http://localhost}"
LAB_OPERATOR_EMAIL="${LAB_OPERATOR_EMAIL:-ana@settledesk.test}"
SEED_USER_PASSWORD="${SEED_USER_PASSWORD:-SettleDesk-Demo-2026!}"
LAB_TOKEN=""

lab_fail() {
  echo "lab: $*" >&2
  exit 1
}

lab_login() {
  [ -n "$LAB_TOKEN" ] && return 0
  response=$(curl -sS -X POST "$SETTLEDESK_URL/api/auth/login" \
    -H 'Content-Type: application/json' \
    -d "{\"email\":\"$LAB_OPERATOR_EMAIL\",\"password\":\"$SEED_USER_PASSWORD\"}") \
    || lab_fail "no answer from $SETTLEDESK_URL. Is the stack up (make up)?"
  LAB_TOKEN=$(printf '%s' "$response" | sed -n 's/.*"accessToken":"\([^"]*\)".*/\1/p')
  [ -n "$LAB_TOKEN" ] || lab_fail "sign-in as $LAB_OPERATOR_EMAIL failed: $response"
}

# lab_call METHOD PATH [JSON BODY] [IDEMPOTENCY KEY]: prints the answer, fails on an HTTP error.
# Redrive and rerun need the key: the same key a second time does nothing.
lab_call() {
  lab_login
  method="$1"
  path="$2"
  body="${3:-}"
  key="${4:-}"
  out=$(mktemp)
  if [ -n "$body" ]; then
    status=$(curl -sS -o "$out" -w '%{http_code}' -X "$method" "$SETTLEDESK_URL$path" \
      -H "Authorization: Bearer $LAB_TOKEN" -H 'Content-Type: application/json' \
      ${key:+-H "Idempotency-Key: $key"} -d "$body")
  else
    status=$(curl -sS -o "$out" -w '%{http_code}' -X "$method" "$SETTLEDESK_URL$path" \
      -H "Authorization: Bearer $LAB_TOKEN" ${key:+-H "Idempotency-Key: $key"})
  fi
  cat "$out"
  echo
  rm -f "$out"
  case "$status" in
    2*) ;;
    *) lab_fail "$method $path answered HTTP $status" ;;
  esac
}

# "on" or "off" as the first argument, "on" when it is missing.
lab_switch() {
  case "${1:-on}" in
    on) echo true ;;
    off) echo false ;;
    *) lab_fail "use 'on' or 'off', not '$1'" ;;
  esac
}

# A whole number, or the default.
lab_number() {
  value="${1:-$2}"
  case "$value" in
    '' | *[!0-9]*) lab_fail "'$value' is not a whole number" ;;
  esac
  echo "$value"
}

lab_uuid() {
  if [ -r /proc/sys/kernel/random/uuid ]; then
    cat /proc/sys/kernel/random/uuid
  elif command -v uuidgen >/dev/null 2>&1; then
    uuidgen | tr 'A-Z' 'a-z'
  else
    od -An -N16 -tx1 /dev/urandom | tr -d ' \n' \
      | sed 's/^\(.\{8\}\)\(.\{4\}\).\(.\{3\}\).\(.\{3\}\)\(.\{12\}\)$/\1-\2-4\3-8\4-\5/'
  fi
}
