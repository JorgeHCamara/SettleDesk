#!/bin/sh
# Smoke tests against a deployed SettleDesk (the CloudFront URL). Reads only, plus one login.
#   scripts/smoke-test.sh https://dxxxxxxxxxxxx.cloudfront.net
# SMOKE_PASSWORD is the seed user password (deploy.yml reads it from SSM and masks it).
# Without it the login checks are skipped and the script says so.
set -eu

base="${1:?usage: smoke-test.sh <base url>}"
base="${base%/}"
email="${SMOKE_EMAIL:-marcus@settledesk.test}"
failures=0

check() {
  # check <name> <expected status> <actual status>
  if [ "$2" = "$3" ]; then
    echo "ok    $1 ($3)"
  else
    echo "FAIL  $1: expected $2, got $3"
    failures=$((failures + 1))
  fi
}

status() { curl -sS -o /tmp/smoke-body -w '%{http_code}' --max-time 60 "$@"; }

check "GET / serves the web app" 200 "$(status "$base/")"
grep -q '<app-root' /tmp/smoke-body || { echo "FAIL  / is not the Angular app"; failures=$((failures + 1)); }
check "GET /settlement falls back to the web app (deep link)" 200 "$(status "$base/settlement")"
check "GET /api/health/ready (API on Lambda, database reachable)" 200 "$(status "$base/api/health/ready")"
check "GET /api/contracts without a token is refused" 401 "$(status "$base/api/contracts")"

if [ -z "${SMOKE_PASSWORD:-}" ]; then
  echo "skip  login checks: SMOKE_PASSWORD is not set"
else
  # CloudFront signs requests to the Function URL; for a body it needs the hash from the client.
  body=$(printf '{"email":"%s","password":"%s"}' "$email" "$SMOKE_PASSWORD")
  hash=$(printf '%s' "$body" | sha256sum | cut -d' ' -f1)
  check "POST /api/auth/login as the seeded analyst" 200 "$(status -X POST "$base/api/auth/login" \
    -H 'Content-Type: application/json' -H "x-amz-content-sha256: $hash" --data "$body")"
  token=$(sed -n 's/.*"accessToken":"\([^"]*\)".*/\1/p' /tmp/smoke-body)
  if [ -z "$token" ]; then
    echo "FAIL  the login answer holds no access token"
    failures=$((failures + 1))
  else
    # Behind CloudFront the Authorization header is the origin signature, so the token
    # travels in X-SettleDesk-Authorization as well.
    check "GET /api/contracts with the token" 200 "$(status "$base/api/contracts" \
      -H "Authorization: Bearer $token" -H "X-SettleDesk-Authorization: Bearer $token")"
    grep -q 'CTR-1042' /tmp/smoke-body || { echo "FAIL  the seeded contract CTR-1042 is missing"; failures=$((failures + 1)); }
    check "GET /api/reconciliation/reports with the token" 200 "$(status "$base/api/reconciliation/reports" \
      -H "Authorization: Bearer $token" -H "X-SettleDesk-Authorization: Bearer $token")"
  fi
fi

rm -f /tmp/smoke-body
[ "$failures" -eq 0 ] || { echo "$failures smoke check(s) failed"; exit 1; }
echo "all smoke checks passed"
