## Agent skills

### Issue tracker

Issues are tracked as local markdown files under `.scratch/<feature>/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default triage labels (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`), stored as `Status:` lines. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.

## MQTT contract

`contract/README.md` is the source of truth for every MQTT topic and message. Read it before touching ingestion, the simulator or firmware.

## Checks

`scripts/check.sh` runs gofmt, vet and tests for every Go module. The pre-commit hook runs it once a clone has `git config core.hooksPath .githooks`.
