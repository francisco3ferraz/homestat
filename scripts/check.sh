#!/bin/sh
set -eu
cd "$(dirname "$0")/.."

unformatted=$(gofmt -l contract simulator)
if [ -n "$unformatted" ]; then
  echo "check: run gofmt -w on:" >&2
  echo "$unformatted" >&2
  exit 1
fi
go vet ./contract/... ./simulator/...
go test ./contract/... ./simulator/...

# The backend tests start Mosquitto and TimescaleDB containers, so Docker must be running.
(
  cd backend
  dotnet format Homestat.slnx --verify-no-changes
  dotnet build Homestat.slnx --nologo -v quiet
  dotnet test --solution Homestat.slnx --no-build
)

# The build regenerates the OpenAPI document the dashboard's types come from.
if ! git diff --quiet -- backend/src/Homestat.Api/openapi.json; then
  echo "check: backend/src/Homestat.Api/openapi.json changed in the build; commit it." >&2
  exit 1
fi

(
  cd dashboard
  [ -d node_modules ] || npm ci
  npm run --silent typecheck
  npx oxlint
)
