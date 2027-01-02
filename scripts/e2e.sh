#!/usr/bin/env bash
# Builds the application and runs the browser journeys against it. Extra arguments go to Playwright.
# Usage: scripts/e2e.sh [--no-build] [playwright arguments]
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"

if [[ "${1:-}" == "--no-build" ]]; then
  shift
else
  (cd "$root/backend" && dotnet build -c Release src/PastureTrack.Api)
  (cd "$root/frontend" && npm run build)
fi

cd "$root/frontend"
npm run e2e -- "$@"
