#!/usr/bin/env bash
# Builds a versioned release of the checked-out commit and proves that it runs.
#   scripts/release.sh 0.7.0
# Writes artifacts/pasturetrack-<version>.tar.gz and its SHA-256, then unpacks the archive, starts
# it read-only over a throwaway database and runs scripts/smoke.sh against it. It publishes and
# deploys nothing. Running the tests is the caller's job; the release workflow does both.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
version="${1:?usage: scripts/release.sh <version>}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.]+)?$ ]] || {
  echo "The version must look like 1.2.3 or 1.2.3-rc.1, not '$version'." >&2
  exit 2
}
if [[ -n "$(git -C "$root" status --porcelain)" ]]; then
  echo "The working tree has changes; a release is built from a commit." >&2
  exit 2
fi
commit="$(git -C "$root" rev-parse HEAD)"

name="pasturetrack-$version"
out="$root/artifacts"
stage="$out/$name"
rm -rf "$stage" "$out/$name.tar.gz" "$out/$name.tar.gz.sha256"
mkdir -p "$stage"

echo "== Application"
cd "$root/frontend"
npm ci --engine-strict --no-audit --no-fund
NG_CLI_ANALYTICS=false npm run build

echo "== Server"
cd "$root/backend"
dotnet publish src/PastureTrack.Api -c Release -o "$stage" \
  -p:Version="$version" -p:SourceRevisionId="$commit"
# Development settings make the server writable; they have no place in a release.
rm "$stage/appsettings.Development.json"
cp -R "$root/frontend/dist/pasturetrack/browser" "$stage/wwwroot"
printf 'version=%s\ncommit=%s\nbuilt=%s\n' "$version" "$commit" "$(date -u +%Y-%m-%dT%H:%M:%SZ)" >"$stage/BUILD"

tar -czf "$out/$name.tar.gz" -C "$out" "$name"
(cd "$out" && { command -v sha256sum >/dev/null && sha256sum "$name.tar.gz" || shasum -a 256 "$name.tar.gz"; } >"$name.tar.gz.sha256")
rm -rf "$stage"

echo "== Verify the archive"
work="$(mktemp -d)"
server=""
cleanup() {
  [[ -n "$server" ]] && kill "$server" 2>/dev/null || true
  rm -rf "$work"
}
trap cleanup EXIT
tar -xzf "$out/$name.tar.gz" -C "$work"
port="${SMOKE_PORT:-8099}"
(
  cd "$work/$name"
  ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://127.0.0.1:$port" \
    Database__Path="$work/smoke.db" Database__InitialiseDemo=true \
    Simulator__AutoStart=true Simulator__IntervalSeconds=60 \
    exec dotnet PastureTrack.Api.dll >"$work/server.log" 2>&1
) &
server=$!
"$root/scripts/smoke.sh" "http://127.0.0.1:$port" || {
  tail -n 40 "$work/server.log" >&2
  exit 1
}
grep -q "$commit" "$work/server.log" || {
  echo "The server did not report the commit it was built from." >&2
  exit 1
}

echo "== Built artifacts/$name.tar.gz from $commit"
cat "$out/$name.tar.gz.sha256"
