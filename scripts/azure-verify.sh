#!/usr/bin/env bash
# Checks the deployed demonstration from outside, as a visitor would see it. It changes nothing:
# every write it tries must be refused.
#   scripts/azure-verify.sh https://<host>
# Waking a replica that has scaled to zero is part of the check, so the first answer may take a while.
set -euo pipefail

base="${1:?usage: scripts/azure-verify.sh <https-url>}"
base="${base%/}"
[[ "$base" == https://* ]] || {
  echo "FAIL: the demonstration is served over HTTPS only, not '$base'" >&2
  exit 1
}
here="$(cd "$(dirname "$0")" && pwd)"
body="$(mktemp)"
trap 'rm -f "$body"' EXIT

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

request() { # <method> <path> [body]: prints the status; the body is left in $body.
  curl --silent --show-error --max-time 60 --output "$body" --write-out '%{http_code}' \
    --request "$1" --header 'Content-Type: application/json' ${3:+--data "$3"} "$base$2"
}

get() { # <path>
  local status
  status="$(request GET "$1")"
  [[ "$status" == 200 ]] || fail "GET $1 answered $status: $(head -c 300 "$body")"
}

json() { # <python expression over d> <message>
  python3 -I -c 'import json,sys; d=json.load(open(sys.argv[1])); sys.exit(0 if eval(sys.argv[2]) else 1)' \
    "$body" "$1" || fail "$2: $(head -c 300 "$body")"
  echo "ok: $2"
}

"$here/smoke.sh" "$base"

status="$(curl --silent --output /dev/null --max-time 30 --write-out '%{http_code}' "http://${base#https://}/health")"
[[ "$status" == 30[178] ]] || fail "plain HTTP answered $status instead of redirecting"
echo "ok: plain HTTP is redirected"

get /api/v1/dashboard
json 'd["totalLivestock"] >= 500' "about 500 animals are seeded"
get '/api/v1/livestock?page=2&pageSize=20&sort=identifier&type=Cattle'
json 'len(d["items"]) == 20 and d["totalCount"] > 20' "the livestock list filters, sorts and pages"
get /api/v1/paddocks
json 'len(d) > 0' "paddocks are there"
get /api/v1/map/positions
json 'len(d) > 0' "the map has positions"
get /api/v1/alerts
get '/api/v1/device-assignments?livestockId=1'
json 'len(d["items"]) > 0' "collar assignment history is there"

for path in /livestock /devices /map /alerts /settings; do
  get "$path"
  grep -q '<app-root' "$body" || fail "the deep link $path does not open the application"
done
echo "ok: deep links open the application"

for write in 'POST /api/v1/devices' 'PUT /api/v1/livestock/1' 'POST /api/v1/livestock/1/archive' \
  'POST /api/v1/device-assignments' 'POST /api/v1/paddocks' 'POST /api/v1/paddock-assignments' \
  'POST /api/v1/alerts/1/acknowledge' 'POST /api/v1/simulator/scenarios' 'PATCH /api/v1/livestock/1'; do
  read -r method path <<<"$write"
  status="$(request "$method" "$path" '{}')"
  [[ "$status" == 403 ]] || fail "$method $path answered $status, not 403"
done
echo "ok: every write is refused by the server"

# The first cycle may still be running just after a cold start.
for attempt in $(seq 1 30); do
  get /api/v1/simulator
  grep -q '"lastCycleAt":"' "$body" && break
  [[ "$attempt" == 30 ]] && fail "the simulator has not reported: $(head -c 300 "$body")"
  sleep 2
done
json 'd["running"] and d["intervalSeconds"] == 120 and not d["lastCycleFailed"] and d["acceptedReadings"] > 0' \
  "the simulator reports every 120 seconds"

echo "All deployment checks passed for $base"
