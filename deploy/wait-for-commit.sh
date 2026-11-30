#!/usr/bin/env bash
# Waits until the app at BASE_URL reports COMMIT in GET /api/status (the `commit` field, from Build:Commit),
# polling every POLL_SECONDS (default 10) for at most TIMEOUT_SECONDS (default 600). Exits 1 if it never
# does. Used by .github/workflows/deploy.yml after it triggers Coolify, and by deploy/smoke-check.sh.
# Needs curl and jq.
#
#   deploy/wait-for-commit.sh https://statnice.example.com 0123abc…
set -euo pipefail

if [[ $# -ne 2 ]]; then
  echo "Usage: $0 <base-url> <commit>" >&2
  exit 2
fi

base_url="${1%/}"
commit="$2"
timeout="${TIMEOUT_SECONDS:-600}"
poll="${POLL_SECONDS:-10}"
deadline=$((SECONDS + timeout))

echo "Waiting up to ${timeout}s for $base_url to report commit $commit …"
reported=''
while true; do
  # A deploy replaces the containers, so failed requests are expected for a while: keep polling.
  reported="$(curl -fsS --max-time 10 "$base_url/api/status" 2>/dev/null | jq -r '.commit // empty' 2>/dev/null || true)"
  if [[ "$reported" == "$commit" ]]; then
    echo "$base_url runs $commit."
    exit 0
  fi
  if ((SECONDS >= deadline)); then
    break
  fi
  sleep "$poll"
done

echo "::error::$base_url did not report commit $commit within ${timeout}s (last reported: ${reported:-nothing})." >&2
exit 1
