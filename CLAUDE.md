## Agent skills

### Issue tracker

Issues are tracked as local markdown files under `.scratch/<feature>/`; `docs/agents/issue-tracker.md` covers reading, creating and closing them.

### Triage labels

Uses the five default triage labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`), stored as `Status:` lines. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.

## MQTT contract

`contract/README.md` is the source of truth for every MQTT topic and message. Read it before touching ingestion, the simulator or firmware.

## Dashboard layout

`dashboard/README.md` says where dashboard code goes: feature folders, the shared folders beneath them and which way imports may point.

## Checks

`scripts/check.sh` runs formatting, build, lint and tests for the Go modules, the backend and the dashboard; `scripts/check.sh go` (or `backend`, `dashboard`) runs one section. The backend tests need Docker running. The pre-commit hook runs the sections the staged files can affect, once a clone has `git config core.hooksPath .githooks`. `scripts/e2e.sh` runs the Playwright tests against a throwaway Compose stack; `E2E_KEEP=1` leaves it up to look at the dashboard.

To iterate on dashboard specs without rebuilding, keep a stack with `E2E_KEEP=1 scripts/e2e.sh`, run `API_URL=http://localhost:8080 npx vite --port 5297` in `dashboard/`, then `HOMESTAT_URL=http://localhost:5297 HOMESTAT_ADMIN_PASSWORD=e2e-admin npx playwright test <spec>`. Specs leave the home changed (a resolved Metric Conflict stays resolved), so a rerun on a kept stack can fail falsely: finish with a full `scripts/e2e.sh`.

Backend tests run from `backend/`, where `global.json` selects the test runner: `dotnet test --project tests/Homestat.Api.Tests -- --filter-class "*DiscoveryTests"` runs one class. New tests build on `tests/Homestat.Api.Tests/Harness`. The Rule Engine's own suite needs no Docker: `dotnet test --project tests/Homestat.RuleEngine.Tests`.

## Review

`CODING_STANDARDS.md` holds the judgement-call rules: comments, domain names, black-box backend tests, commit size. Review against it.
