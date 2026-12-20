# Working on Homestat

Homestat is finished; work on it is maintenance: bug fixes, dependency bumps, small tweaks. [docs/architecture.md](docs/architecture.md) shows how the parts fit together.

## Domain docs

Single-context: one root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.

## Specs

A bigger change starts with a spec in the local `.scratch/` folder, which git ignores; `docs/agents/issue-tracker.md` says where specs and tickets go and how they're marked done.

## MQTT contract

`contract/README.md` is the source of truth for every MQTT topic and message. Read it before touching ingestion, the simulator or firmware.

## Dashboard layout

`dashboard/README.md` says where dashboard code goes: feature folders, the shared folders beneath them and which way imports may point.

## Checks

`scripts/check.sh` runs formatting, build, lint and tests for the Go modules, the backend, the dashboard and the firmware; `scripts/check.sh go` (or `backend`, `dashboard`, `firmware`, `firmware-host`) runs one section. The backend tests need Docker running. The pre-commit hook runs the sections the staged files can affect, once a clone has `git config core.hooksPath .githooks`. `scripts/e2e.sh` runs the Playwright tests against a throwaway Compose stack; `E2E_KEEP=1` leaves it up to look at the dashboard.

Iterating on one dashboard spec without rebuilding, or screenshotting a page: `dashboard/e2e/README.md`.

Running `idf.py` or the firmware's PC tests, or checking a change on the attached ESP32: `firmware/README.md`.

Backend tests, one class of them, the Docker-free Rule Engine suite and the test harness: `backend/README.md`.

## Commits

Pull requests merge on GitHub, so the local `main` lags: branch from `origin/main` after a `git fetch`. Commit messages are one line, `type: msg`, with no body or trailers; the commit-msg hook refuses anything else.

## Review

`CODING_STANDARDS.md` holds the judgement-call rules: comments, domain names, black-box backend tests, commit size. Review changes against it.
