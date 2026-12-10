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
