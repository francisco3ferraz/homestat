#!/bin/sh
# Runs the Playwright tests against a throwaway stack: its own Compose project and volumes,
# removed afterwards, so the dev database never gets migrations that aren't committed yet.
# It binds the same ports as the dev stack, so it stops before building anything while that runs. With E2E_KEEP=1 the
# stack stays up afterwards, to look at the dashboard on localhost:8080 without building it again; take it down with the
# command it prints. Every run starts from empty volumes, even when a kept stack is still up: the tests change the home
# and expect to find it new. Arguments go to Playwright, so `scripts/e2e.sh login` runs only the specs matching "login".
# The dev stack comes back whenever Docker starts, as the laptop needs; E2E_STOP_DEV=1 stops it rather than giving up.
set -eu
root="$(cd "$(dirname "$0")/.." && pwd)"

# Its own credentials, over any in .env, and the console Notifier, so no test ever sends a real WhatsApp.
export ADMIN_PASSWORD=e2e-admin MQTT_DEVICE_PASSWORD=e2e-device MQTT_BACKEND_PASSWORD=e2e-backend NOTIFIER_CHANNEL=console
export HOMESTAT_ADMIN_PASSWORD="$ADMIN_PASSWORD"

compose() { docker compose -f "$root/compose.yaml" -p homestat-e2e --profile simulator "$@"; }

if [ -n "$(docker ps -q --filter label=com.docker.compose.project=homestat)" ]; then
  if [ "${E2E_STOP_DEV:-}" = 1 ]; then
    docker compose -p homestat stop
  else
    echo "e2e: the dev stack holds the ports this one needs; stop it with: docker compose -p homestat stop (or rerun with E2E_STOP_DEV=1)" >&2
    exit 1
  fi
fi
compose down -v

if [ "${E2E_KEEP:-}" = 1 ]; then
  trap 'echo "e2e: the stack is still up on localhost:8080; log in as admin, password $ADMIN_PASSWORD. Take it down with:
ADMIN_PASSWORD=$ADMIN_PASSWORD MQTT_DEVICE_PASSWORD=$MQTT_DEVICE_PASSWORD MQTT_BACKEND_PASSWORD=$MQTT_BACKEND_PASSWORD docker compose -f $root/compose.yaml -p homestat-e2e --profile simulator down -v"' EXIT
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
if ! npx playwright test "$@"; then
  compose logs
  exit 1
fi
