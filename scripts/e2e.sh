#!/bin/sh
# Runs the Playwright tests against a throwaway stack: its own Compose project and volumes,
# removed afterwards, so the dev database never gets migrations that aren't committed yet.
# It binds the same ports as the dev stack, so stop that first. With E2E_KEEP=1 the stack stays up afterwards, to look
# at the dashboard on localhost:8080 without building it again; take it down with the command it prints.
set -eu
root="$(cd "$(dirname "$0")/.." && pwd)"

compose() { docker compose -f "$root/compose.yaml" -p homestat-e2e --profile simulator "$@"; }

if [ "${E2E_KEEP:-}" = 1 ]; then
  trap 'echo "e2e: the stack is still up on localhost:8080; take it down with: docker compose -f $root/compose.yaml -p homestat-e2e --profile simulator down -v"' EXIT
else
  trap 'compose down -v' EXIT
fi
compose up -d --build
if ! timeout 120 sh -c 'until curl -sf localhost:8080/health >/dev/null; do sleep 2; done'; then
  echo "e2e: the backend wasn't healthy after 120 s" >&2
  compose logs
  exit 1
fi

cd "$root/dashboard"
[ -d node_modules ] || npm ci
if ! npx playwright test; then
  compose logs
  exit 1
fi
