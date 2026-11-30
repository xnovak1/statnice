#!/usr/bin/env bash
# Builds the app images from source (docker-compose.build.yml) and starts the production Compose stack with a
# fake OpenRouter (docker-compose.smoke.yml), checks that the backend reports the commit it was built from,
# that an answer streams through nginx as several separate events (frontend/e2e/stream-smoke-check.ts), and
# removes the stack and its volumes again. Needs Docker with Compose, Node.js, curl and jq.
#
#   deploy/smoke-check.sh
#
# SMOKE_PORT picks the host port for the frontend (default 8088); SMOKE_SKIP_BUILD=1 reuses images built
# earlier (statnice-frontend:local, statnice-backend:local); then the commit is checked only when SMOKE_COMMIT
# names the one those images were built with.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
port="${SMOKE_PORT:-8088}"

# Throwaway values for the required settings: the stack lives only for this check.
export POSTGRES_PASSWORD=smoke-check-only
export Admin__Password=smoke-check-only-password
export OpenRouter__ApiKey=smoke-check-only
export Captcha__HmacKey=smoke-check-only-captcha-key-of-32-chars
export FRONTEND_PORT="$port"
# The commit the backend image is built with; checked below as the deploy workflow does in production.
commit="$(git -C "$here/.." rev-parse HEAD 2>/dev/null || echo smoke-check)"
export STATNICE_BUILD_COMMIT="${SMOKE_COMMIT:-$commit}"

compose=(docker compose -p statnice-smoke -f "$here/docker-compose.yml" -f "$here/docker-compose.build.yml"
  -f "$here/docker-compose.smoke.yml")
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

# The backend reports the commit it was built from (GET /api/status), which the deploy workflow waits for.
if [[ "${SMOKE_SKIP_BUILD:-}" != 1 || -n "${SMOKE_COMMIT:-}" ]]; then
  TIMEOUT_SECONDS=0 "$here/wait-for-commit.sh" "http://localhost:$port" "$STATNICE_BUILD_COMMIT"
fi

# The SPA and its history fallback.
curl -fsS "http://localhost:$port/" | grep -q '<div id="root">' || { echo "FAIL: / does not serve the SPA" >&2; exit 1; }
curl -fsS "http://localhost:$port/documents/does-not-exist" | grep -q '<div id="root">' \
  || { echo "FAIL: client-side routes do not fall back to index.html" >&2; exit 1; }

SMOKE_BASE_URL="http://localhost:$port" node "$here/../frontend/e2e/stream-smoke-check.ts"
