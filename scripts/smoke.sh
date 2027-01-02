#!/usr/bin/env bash
# Checks a running read-only release from outside, as a visitor would see it.
#   scripts/smoke.sh http://localhost:8080
# Exits non-zero at the first thing that is wrong. It changes nothing: every write it tries must
# be refused. Run it after every deployment (architecture overview, read-only rule 4).
set -euo pipefail

base="${1:?usage: scripts/smoke.sh <base-url>}"
base="${base%/}"
body="$(mktemp)"
trap 'rm -f "$body"' EXIT

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

# request <method> <path>: prints the status; the body is left in $body.
request() {
  curl --silent --show-error --max-time 20 --output "$body" --write-out '%{http_code}' \
    --request "$1" --header 'Content-Type: application/json' ${3:+--data "$3"} "$base$2"
}

expect() { # <status> <method> <path> [body]
  local status
  status="$(request "$2" "$3" "${4:-}")"
  [[ "$status" == "$1" ]] || fail "$2 $3 answered $status, not $1"
  echo "ok: $2 $3 -> $status"
}

contains() {
  grep -q -- "$1" "$body" || fail "the answer does not contain $1: $(head -c 300 "$body")"
}

# The first start creates and seeds the database, so readiness is waited for.
for _ in $(seq 1 60); do
  [[ "$(request GET /health/ready 2>/dev/null || true)" == 200 ]] && break
  sleep 2
done
expect 200 GET /health
expect 200 GET /health/ready

expect 200 GET /
contains '<app-root'
expect 200 GET /dashboard # a deep link opens the application
contains '<app-root'
expect 404 GET /api/v1/unknown

expect 200 GET /api/v1/config
contains '"readOnly":true'
expect 200 GET /api/v1/capabilities
! grep -q 'true' "$body" || fail "a capability is offered: $(cat "$body")"
expect 200 GET /api/v1/dashboard
contains '"totalLivestock":'

expect 403 POST /api/v1/livestock '{"identifier":"SMOKE-1","type":"Cattle"}'
contains 'urn:pasturetrack:problem:read-only'
contains '"traceId"'
expect 403 PUT /api/v1/settings/thresholds '{}'
expect 403 DELETE '/api/v1/paddocks/1?version=0'
expect 403 POST /api/v1/simulator/stop '{}'

expect 200 POST '/hubs/monitoring/negotiate?negotiateVersion=1'
contains 'connectionToken'

expect 200 GET /api/v1/simulator
echo "All checks passed for $base"
