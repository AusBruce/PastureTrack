#!/usr/bin/env bash
# Looks inside a built image before it is published: a public image can be read by anyone.
#   scripts/check-image.sh pasturetrack:latest
# Fails on a database, development or local settings, an environment file or a key, and, when
# gitleaks is available (GITLEAKS), on anything in the application that looks like a secret.
set -euo pipefail

image="${1:?usage: scripts/check-image.sh <image>}"
work="$(mktemp -d)"
container=""
cleanup() {
  [[ -n "$container" ]] && docker rm "$container" >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

container="$(docker create "$image")"
docker export "$container" >"$work/image.tar"
tar -tf "$work/image.tar" >"$work/files"
grep -q '^app/PastureTrack.Api.dll$' "$work/files" || fail "the application is not where it is expected"

# Only what the build adds: the base image's own certificates and package lists are not ours.
found="$(grep -E '^(app|data|home|root|source)/' "$work/files" |
  grep -Ei '(\.(db|db-wal|db-shm|sqlite|sqlite3|pem|pfx|p12|key)$)|appsettings\.(Development|Local)\.json|\.local\.json$|(^|/)\.env|(^|/)\.git/|(^|/)\.azure/|secrets\.json$' || true)"
[[ -z "$found" ]] || fail "the image holds files that must not be published:
$found"
echo "ok: no database, local settings, environment file or key"

[[ "$(docker image inspect --format '{{.Config.User}}' "$image")" != "" ]] || fail "the image runs as root"
echo "ok: runs as a non-root user"

settings="$(docker image inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$image")"
! grep -Eiq '(password|secret|token|apikey|api_key|connectionstring)[^=]*=' <<<"$settings" ||
  fail "an environment variable in the image looks like a credential"
echo "ok: no credential among the image's environment variables"

gitleaks="${GITLEAKS:-gitleaks}"
if command -v "$gitleaks" >/dev/null; then
  mkdir "$work/files-app"
  tar -xf "$work/image.tar" -C "$work/files-app" app
  "$gitleaks" dir --redact --no-banner "$work/files-app"
else
  echo "skipped: gitleaks is not available, so the contents were not scanned for secrets"
fi
