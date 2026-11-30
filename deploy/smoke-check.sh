#!/usr/bin/env bash
# Builds and starts the production Compose stack with a fake OpenRouter (docker-compose.smoke.yml), checks
# that an answer streams through nginx as several separate events (frontend/e2e/stream-smoke-check.ts), and
# removes the stack and its volumes again. Needs Docker with Compose and Node.js.
#
#   deploy/smoke-check.sh
#
# SMOKE_PORT picks the host port for the frontend (default 8088); SMOKE_SKIP_BUILD=1 reuses images built
# earlier (statnice-smoke-frontend, statnice-smoke-backend).
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
port="${SMOKE_PORT:-8088}"

# Throwaway values for the required settings: the stack lives only for this check.
export POSTGRES_PASSWORD=smoke-check-only
export Admin__Password=smoke-check-only-password
export OpenRouter__ApiKey=smoke-check-only
export Captcha__HmacKey=smoke-check-only-captcha-key-of-32-chars
export FRONTEND_PORT="$port"

compose=(docker compose -p statnice-smoke -f "$here/docker-compose.yml" -f "$here/docker-compose.smoke.yml")
trap '"${compose[@]}" down --volumes --remove-orphans >/dev/null 2>&1 || true' EXIT

if [[ "${SMOKE_SKIP_BUILD:-}" != 1 ]]; then
  "${compose[@]}" build
fi
"${compose[@]}" up -d --wait

echo "Waiting for the backend behind nginx on http://localhost:$port …"
for _ in $(seq 1 60); do
  if curl -fsS "http://localhost:$port/api/status" 2>/dev/null | grep -q '"ready"'; then
    break
  fi
  sleep 2
done
curl -fsS "http://localhost:$port/api/status" | grep -q '"ready"' || {
  echo "The backend did not become ready:" >&2
  "${compose[@]}" logs backend >&2
  exit 1
}

# The SPA and its history fallback.
curl -fsS "http://localhost:$port/" | grep -q '<div id="root">' || { echo "FAIL: / does not serve the SPA" >&2; exit 1; }
curl -fsS "http://localhost:$port/documents/does-not-exist" | grep -q '<div id="root">' \
  || { echo "FAIL: client-side routes do not fall back to index.html" >&2; exit 1; }

SMOKE_BASE_URL="http://localhost:$port" node "$here/../frontend/e2e/stream-smoke-check.ts"
