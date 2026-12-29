#!/usr/bin/env bash
# Formatting, linting, static analysis and secret scanning. Tests are run separately.
# Usage: scripts/quality.sh [all|frontend|backend|secrets] [--fix]
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
target=all
fix=false

for arg in "$@"; do
  case "$arg" in
    all | frontend | backend | secrets) target="$arg" ;;
    --fix) fix=true ;;
    *)
      echo "Usage: scripts/quality.sh [all|frontend|backend|secrets] [--fix]" >&2
      exit 2
      ;;
  esac
done

frontend() {
  echo "== Frontend: Prettier, ESLint, import boundaries"
  cd "$root/frontend"
  if $fix; then npm run format; fi
  npm run lint
}

backend() {
  echo "== Backend: dotnet format, analyzers"
  cd "$root/backend"
  dotnet restore --locked-mode
  if $fix; then dotnet format --no-restore; fi
  dotnet format --no-restore --verify-no-changes
  dotnet build -c Release --no-restore --no-incremental
}

secrets() {
  echo "== Secrets: gitleaks"
  local gitleaks="${GITLEAKS:-gitleaks}"
  if ! command -v "$gitleaks" >/dev/null; then
    echo "gitleaks not found. Install it (macOS: brew install gitleaks) or set GITLEAKS to its path." >&2
    return 1
  fi
  cd "$root"
  "$gitleaks" git --redact --no-banner .                        # committed history
  "$gitleaks" git --redact --no-banner --pre-commit --staged .  # staged changes
  "$gitleaks" git --redact --no-banner --pre-commit .           # unstaged changes
}

# Not run in subshells with "||", so that "set -e" stays in force inside each step.
case "$target" in
  all)
    (frontend)
    (backend)
    (secrets)
    ;;
  *) ("$target") ;;
esac

echo "Quality checks passed."
