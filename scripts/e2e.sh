#!/bin/sh
# Runs the Playwright tests against a throwaway stack: its own Compose project and volumes,
# removed afterwards, so the dev database never gets migrations that aren't committed yet.
# It publishes its own ports (dashboard 18080, broker 11883, simulator control 18081), so it runs beside the dev stack,
# which the board in the home keeps using. With E2E_KEEP=1 the stack stays up afterwards, to look at the dashboard on
# localhost:18080 without building it again; take it down with the command it prints. Every run starts from empty
# volumes, even when a kept stack is still up: the tests change the home and expect to find it new. Arguments go to
# Playwright, so `scripts/e2e.sh login` runs only the specs matching "login".
# E2E_AT=2027-01-01T12:00Z starts the backend's clock at that time, for the Compare spec, whose cases depend on the date:
# the other specs and the database keep the real one. It must be in the future, as the browser would drop the session
# cookie of a backend that lives in the past.
set -eu
root="$(cd "$(dirname "$0")/.." && pwd)"

export HOMESTAT_PORT=18080 MQTT_PORT=11883 SIM_CONTROL_PORT=18081
export HOMESTAT_URL=http://localhost:$HOMESTAT_PORT SIMULATOR_URL=http://localhost:$SIM_CONTROL_PORT

# Its own credentials, over any in .env, and the console Notifier, so no test ever sends a real WhatsApp.
export ADMIN_PASSWORD=e2e-admin MQTT_DEVICE_PASSWORD=e2e-device MQTT_BACKEND_PASSWORD=e2e-backend NOTIFIER_CHANNEL=console
export HOMESTAT_ADMIN_PASSWORD="$ADMIN_PASSWORD"
# Only simulated Devices take updates here, over Compose's own network. Rollouts pass and fail in seconds, not minutes.
export DEVICE_BACKEND_URL=http://backend:8080 ROLLOUT_PASS_AFTER=00:00:05 ROLLOUT_FAIL_AFTER=00:01:00
# The Compare spec seeds its Readings by this timezone's days.
export HOME_TIMEZONE=Europe/Lisbon

if [ -n "${E2E_AT:-}" ]; then
  faketime="@$(date -u -d "$E2E_AT" '+%Y-%m-%d %H:%M:%S')"
  if [ "$(date -d "$E2E_AT" +%s)" -le "$(date +%s)" ]; then
    echo "e2e: E2E_AT=$E2E_AT isn't in the future" >&2
    exit 1
  fi
fi

compose() { docker compose -f "$root/compose.yaml" -p homestat-e2e --profile simulator "$@"; }

cd "$root/dashboard"
[ -d node_modules ] || npm ci
# The image build would stop on a type error too, but only minutes later, and after a kept stack was taken down.
npm run --silent typecheck

compose down -v

trap 'compose down -v' EXIT
compose build
if [ -n "${E2E_AT:-}" ]; then
  # Over the stack's own backend image, so the one that is deployed never carries the library. The next run builds it anew.
  docker build -t homestat-e2e-backend --build-arg "FAKETIME=$faketime" - <<'EOF'
FROM homestat-e2e-backend
USER root
RUN apt-get update && apt-get install -y --no-install-recommends libfaketime && ln -s /usr/lib/*/faketime/libfaketimeMT.so.1 /usr/local/lib/faketime.so
USER app
ARG FAKETIME
ENV LD_PRELOAD=/usr/local/lib/faketime.so FAKETIME=$FAKETIME FAKETIME_DONT_FAKE_MONOTONIC=1
EOF
fi
compose up -d
if ! timeout 120 sh -c 'until curl -sf $HOMESTAT_URL/health >/dev/null; do sleep 2; done'; then
  echo "e2e: the backend wasn't healthy after 120 s" >&2
  compose logs
  exit 1
fi

# Only a stack that came up is worth keeping.
if [ "${E2E_KEEP:-}" = 1 ]; then
  trap 'echo "e2e: the stack is still up on $HOMESTAT_URL; log in as admin, password $ADMIN_PASSWORD. Take it down with:
ADMIN_PASSWORD=$ADMIN_PASSWORD MQTT_DEVICE_PASSWORD=$MQTT_DEVICE_PASSWORD MQTT_BACKEND_PASSWORD=$MQTT_BACKEND_PASSWORD DEVICE_BACKEND_URL=$DEVICE_BACKEND_URL HOME_TIMEZONE=$HOME_TIMEZONE docker compose -f $root/compose.yaml -p homestat-e2e --profile simulator down -v"' EXIT
fi

if ! npx playwright test "$@"; then
  compose logs
  exit 1
fi
