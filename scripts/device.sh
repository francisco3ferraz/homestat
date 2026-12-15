#!/bin/sh
# Usage: scripts/device.sh <device-id>
# Shows one Device as the dev stack sees it: the backend's view from /api/devices, the broker's retained announce and
# status, and the Device's last connections in the broker's log. For checking a board after a flash: a stale announce
# or an "offline" status here means its messages aren't reaching the broker.
set -eu
cd "$(dirname "$0")/.."
id=${1:?usage: scripts/device.sh <device-id>}
set -a
. ./.env
set +a
: "${ADMIN_PASSWORD:?set ADMIN_PASSWORD in .env}" "${MQTT_BACKEND_PASSWORD:?set MQTT_BACKEND_PASSWORD in .env}"

jar=$(mktemp)
trap 'rm -f "$jar"' EXIT
curl -sf -c "$jar" -H 'content-type: application/json' \
  -d "{\"username\":\"admin\",\"password\":\"$ADMIN_PASSWORD\"}" localhost:8080/api/login >/dev/null
echo "== backend"
curl -sf -b "$jar" localhost:8080/api/devices | jq ".[] | select(.id == \"$id\") | del(.sensors)"

echo "== broker, retained"
docker compose exec -T mosquitto mosquitto_sub -h localhost -u backend -P "$MQTT_BACKEND_PASSWORD" \
  -t "homestat/devices/$id/announce" -t "homestat/devices/$id/status" -v --retained-only -W 2 || true

echo "== broker, last connections"
docker compose logs mosquitto 2>&1 | grep "$id" | tail -5
