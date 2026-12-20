## Agent skills

### Issue tracker

Issues are tracked as local markdown files at `.scratch/<feature>/issues/NN-<slug>.md`; `docs/agents/issue-tracker.md` covers reading, creating and closing them.

### Triage labels

Uses the five default triage labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`), stored as `Status:` lines. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.

## MQTT contract

`contract/README.md` is the source of truth for every MQTT topic and message. Read it before touching ingestion, the simulator or firmware.

## Dashboard layout

`dashboard/README.md` says where dashboard code goes: feature folders, the shared folders beneath them and which way imports may point.

## Checks

`scripts/check.sh` runs formatting, build, lint and tests for the Go modules, the backend, the dashboard and the firmware; `scripts/check.sh go` (or `backend`, `dashboard`, `firmware`, `firmware-host`) runs one section. The backend tests need Docker running. The firmware section exports ESP-IDF from `~/esp/esp-idf` itself (`idf.py` by hand still needs `. ~/esp/esp-idf/export.sh`, see `firmware/README.md`); CI runs only its formatting and PC tests, as `scripts/check.sh firmware-host`, which needs clang-format and `IDF_PATH` but no exported ESP-IDF. An ESP32 is attached at `/dev/ttyUSB0`, with the home's Wi-Fi and broker settings in `firmware/sdkconfig.secrets`: flash it and capture its serial log (`firmware/README.md`) to check a ticket's on-board criteria, with the Compose stack (`docker compose up -d --build`) as its broker and dashboard. The firmware's PC tests alone: `firmware/test/run.sh`. The pre-commit hook runs the sections the staged files can affect, once a clone has `git config core.hooksPath .githooks`. `scripts/e2e.sh` runs the Playwright tests against a throwaway Compose stack; `E2E_KEEP=1` leaves it up to look at the dashboard.

Iterating on one dashboard spec without rebuilding: `dashboard/e2e/README.md`.

Staging part of a file's changes, such as a ticket's own hunks beside the fake SHT31: `scripts/stage-hunks.sh --drop <text> <file>...` leaves out every hunk that mentions the text.

Backend tests run from `backend/`, where `global.json` selects the test runner: `dotnet test --project tests/Homestat.Api.Tests -- --filter-class "*DiscoveryTests"` runs one class. New tests build on `tests/Homestat.Api.Tests/Harness`. The Rule Engine's own suite needs no Docker: `dotnet test --project tests/Homestat.RuleEngine.Tests`.

## Commits

Working a ticket, commit each slice when its tests pass, before starting the next; the pre-commit hook checks it. Review then runs on the commits since the ticket began, and its fixes go on top.

## Review

`CODING_STANDARDS.md` holds the judgement-call rules: comments, domain names, black-box backend tests, commit size. Review against it with `mattpocock-skills:code-review`, which also checks the ticket.
