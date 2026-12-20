# Homestat backend

The .NET 10 backend: it ingests the [MQTT contract](../contract/README.md), stores Readings in TimescaleDB, judges Alert Rules, sends Notifications, runs Rollouts, and serves the dashboard with its REST API and event stream. [docs/architecture.md](../docs/architecture.md) shows where it sits.

## Projects

| Project | What lives there |
| --- | --- |
| `src/Homestat.Api` | The backend itself: one folder per domain area (`Devices/`, `Rooms/`, `Metrics/`, `Readings/`, `Alerts/`, `Persons/`, `Notifications/`, `Comparisons/`, `Firmware/`, `Status/`, `Access/`), plus `Ingestion/` (the MQTT subscriber that routes each message), `Contract/` (validation against the contract's schemas), `Live/` (the SSE event stream at `/api/events`) and `Storage/` (the SQL migrations and the migrator that runs them at startup). The build writes `openapi.json`, from which the dashboard generates its types. In the Docker image it also serves the built dashboard. |
| `src/Homestat.RuleEngine` | The Alert logic, pure: no I/O and no clock of its own. `Engine.Evaluate` takes the Alert Rules, the open Alerts and what just happened (a Reading, time passing, a Device moved or forgotten, a rule edited, disabled or deleted), and returns what changes. |
| `src/Homestat.AppHost` | The Aspire host for development: the broker and the database in containers, the backend, the Vite dev server and the simulator, with logs and traces in the Aspire dashboard. |
| `src/Homestat.ServiceDefaults` | Settings every service shares: OpenTelemetry, the `/health` and `/alive` endpoints, and retries for HTTP clients. |

Its required settings are in [compose.yaml](../compose.yaml), and the backend refuses to start without them.

## Run it

```sh
dotnet run --project src/Homestat.AppHost
```

The backend is then at http://localhost:5296 and the dashboard's dev server at http://localhost:5297, logging in as `admin` with the password `homestat-admin`.

## Test it

From this folder, where `global.json` selects Microsoft.Testing.Platform as the test runner:

| Command | Runs |
| --- | --- |
| `dotnet test --solution Homestat.slnx` | Every backend test. Docker must be running: the tests start Mosquitto and TimescaleDB through Testcontainers. |
| `dotnet test --project tests/Homestat.Api.Tests -- --filter-class "*DiscoveryTests"` | One class. `*` works only at either end of the filter. |
| `dotnet test --project tests/Homestat.RuleEngine.Tests` | The Rule Engine's own suite, in seconds and without Docker. |

`scripts/check.sh backend`, from the repo root, also checks the formatting and the build.

The backend is tested as a black box. `tests/Homestat.Api.Tests/Harness` starts the real backend against a real broker and database. Tests talk to it as a Device and the dashboard would: fake Devices publish MQTT, and the tests call REST, read the event stream and look at the Notifications a fake Notifier received. Only the clock and the Notifier are swapped. Write new tests the same way, not against internal types or database rows. The Rule Engine is the one exception: its tests call `Engine.Evaluate` directly. [CODING_STANDARDS.md](../CODING_STANDARDS.md#backend-tests) has the details.

## Migrations

`src/Homestat.Api/Storage/Migrations/` holds numbered SQL files. At startup the backend runs, in order, each one the database hasn't recorded yet. It records them by file name only.

Never edit or delete a committed migration. A database that has already run it never sees the edit, so the home's database and a fresh one would differ without anything saying so. Change the schema in a new migration instead. `scripts/check-migrations.sh` refuses changes to a migration that exists on `origin/main`; the pre-commit hook and CI run it. A migration that moves or fills in data also gets a test in `MigrationTests`.
