#!/bin/sh
# Usage: scripts/check.sh [go] [backend] [dashboard] [firmware] [firmware-host]
#        scripts/check.sh --inputs <section>...   prints the paths those sections read
# With no arguments it runs every section. A section that already passed on exactly the files it reads is skipped,
# so the pre-commit hook doesn't repeat a run that just passed; CHECK_FRESH=1 runs it anyway.
# A new section also needs its paths mapped in .githooks/pre-commit and a place in .github/workflows/check.yml, unless
# another section already runs it, as firmware runs firmware-host.
set -eu
cd "$(dirname "$0")/.."

# The files each section reads, besides this script.
inputs() {
  for s in "$@"; do
    case "$s" in
      # The contract test validates the firmware's expected messages.
      go) echo contract simulator go.work go.work.sum firmware/test/expected ;;
      # The backend tests run the contract's golden examples and the Mosquitto config.
      backend) echo backend contract deploy ;;
      # The dashboard's types come from the OpenAPI document the backend build writes.
      dashboard) echo dashboard backend/src/Homestat.Api/openapi.json ;;
      # The core's tests read the contract's golden update commands.
      firmware | firmware-host) echo firmware contract/examples ;;
    esac
  done
}

if [ "${1:-}" = --inputs ]; then
  shift
  inputs "$@"
  exit 0
fi

sections=${*:-go backend dashboard firmware}
want() {
  case " $sections " in *" $1 "*) return 0 ;; esac
  return 1
}

# Shared by every worktree of the clone, so a pass in the hook's temporary worktree counts in the main one too.
passed="$(git rev-parse --git-common-dir)/check-passed"

# A tree hash of the section's files as they are on disk, uncommitted and untracked ones included, ignored ones not.
fingerprint() {
  index=$(mktemp)
  rm -f "$index"
  # shellcheck disable=SC2046
  GIT_INDEX_FILE=$index git add -A -- scripts/check.sh $(inputs "$1")
  GIT_INDEX_FILE=$index git write-tree
  rm -f "$index"
}

# Whether the section still has to run on these files; taken before it runs, as the build may rewrite some of them.
fresh() {
  section_fingerprint=$(fingerprint "$1")
  if [ "${CHECK_FRESH:-}" != 1 ] && grep -qx "$1 $section_fingerprint" "$passed" 2>/dev/null; then
    echo "check: $1 already passed on these files; skipping (CHECK_FRESH=1 runs it)" >&2
    return 1
  fi
}

# Records the fingerprint fresh took for the same section, as each section's block calls the two in turn.
record() {
  echo "$1 $section_fingerprint" >>"$passed"
  echo "check: $1 passed" >&2
}

if want go && fresh go; then
  unformatted=$(gofmt -l contract simulator)
  if [ -n "$unformatted" ]; then
    echo "check: run gofmt -w on:" >&2
    echo "$unformatted" >&2
    exit 1
  fi
  go vet ./contract/... ./simulator/...
  # The simulator runs every Device on its own goroutine, so the tests run under the race detector.
  go test -race ./contract/... ./simulator/...
  record go
fi

if want backend && fresh backend; then
  # The backend tests start Mosquitto and TimescaleDB containers, so Docker must be running; checked before the slow steps.
  if ! docker info >/dev/null 2>&1; then
    echo "check: start Docker; the backend tests run Mosquitto and TimescaleDB in containers." >&2
    exit 1
  fi
  (
    cd backend
    dotnet format Homestat.slnx --verify-no-changes
    # The build regenerates the OpenAPI document the dashboard's types come from; checked before the slow tests. The
    # document as it was before the build counts, not as committed, so uncommitted work that already regenerated it
    # passes. The pre-commit hook runs this on the staged snapshot, so a commit still can't leave it stale.
    openapi_before=$(git hash-object src/Homestat.Api/openapi.json)
    dotnet build Homestat.slnx --nologo -v quiet
    if [ "$openapi_before" != "$(git hash-object src/Homestat.Api/openapi.json)" ]; then
      echo "check: backend/src/Homestat.Api/openapi.json changed in the build; commit it with the change that caused it." >&2
      exit 1
    fi
    # The event stream's summary is how a client learns its event types, so it names every one the backend sends.
    undocumented=$(grep -o '= "[a-z-]*";' src/Homestat.Api/Live/LiveEventTypes.cs | tr -d '="; ' | while read -r type; do
      grep -q "$type" src/Homestat.Api/openapi.json || echo "$type"
    done)
    if [ -n "$undocumented" ]; then
      echo "check: the StreamEvents summary (Live/LiveEventEndpoints.cs) doesn't name these event types:" $undocumented >&2
      exit 1
    fi
    # The full output is kept, so a failure that a rerun doesn't repeat can still be named afterwards.
    mkdir -p TestResults
    log=TestResults/check-tests.log
    {
      status=0
      dotnet test --solution Homestat.slnx --no-build || status=$?
      echo "$status" >TestResults/check-tests.exit
    } 2>&1 | tee "$log"
    if [ "$(cat TestResults/check-tests.exit)" != 0 ]; then
      echo "check: backend tests failed; full output in backend/$log. Failed:" >&2
      # Each failure with the lines after it, which hold its message, such as what a wait gave up on.
      grep -A3 '^failed ' "$log" >&2 || true
      exit 1
    fi
  )
  record backend
fi

if want dashboard && fresh dashboard; then
  (
    cd dashboard
    [ -d node_modules ] || npm ci
    if ! npx prettier --check . >/dev/null 2>&1; then
      echo "check: run npm run format in dashboard; Prettier would change:" >&2
      npx prettier --list-different . >&2 || true
      exit 1
    fi
    npm run --silent typecheck
    npx oxlint --deny-warnings
  )
  record dashboard
fi

# The formatting and the core's tests need clang-format and Unity but not ESP-IDF, so CI runs them on their own.
firmware_host() {
  if ! command -v clang-format >/dev/null; then
    echo "check: put clang-format 19 on the path, such as ESP-IDF's esp-clang; firmware/README.md says how." >&2
    exit 1
  fi
  (
    cd firmware
    # shellcheck disable=SC2046
    clang-format --dry-run --Werror $(git ls-files -co --exclude-standard -- '*.c' '*.h')
    test/run.sh
  )
}

if want firmware-host && fresh firmware-host; then
  firmware_host
  record firmware-host
fi

if want firmware && fresh firmware; then
  # An agent's shell, and a commit made from an editor, start without ESP-IDF exported.
  if ! command -v idf.py >/dev/null && [ -f "$HOME/esp/esp-idf/export.sh" ]; then
    # shellcheck disable=SC1091
    . "$HOME/esp/esp-idf/export.sh" >/dev/null
  fi
  if ! command -v idf.py >/dev/null; then
    echo "check: export ESP-IDF (. ~/esp/esp-idf/export.sh) with its esp-clang tool installed; firmware/README.md says how." >&2
    exit 1
  fi
  firmware_host
  (
    cd firmware
    # The build prints every compiler command, kilobytes each, so a failure shows only the error lines.
    log=build/check-build.log
    if ! idf.py build >"$log" 2>&1; then
      grep -E 'error:|Error|undefined reference' "$log" >&2 || true
      echo "check: firmware build failed; full output in firmware/$log" >&2
      exit 1
    fi
  )
  record firmware
fi
