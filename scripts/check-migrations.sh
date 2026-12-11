#!/bin/sh
# Fails when a migration that already exists at the given ref (default origin/main) has been edited or deleted.
# The migrator records migrations by file name only, so a database that has run one never sees a later edit:
# change the schema in a new migration instead.
# Usage: scripts/check-migrations.sh [ref]
set -eu
cd "$(dirname "$0")/.."

base=${1:-origin/main}
if ! git rev-parse --verify --quiet "$base^{commit}" >/dev/null; then
  echo "check-migrations: no commit $base to compare against; skipped." >&2
  exit 0
fi

changed=$(git diff --name-only --diff-filter=MD "$base" -- backend/src/Homestat.Api/Storage/Migrations)
if [ -n "$changed" ]; then
  echo "check-migrations: these migrations exist at $base and must not change; add a new migration instead:" >&2
  echo "$changed" >&2
  exit 1
fi
