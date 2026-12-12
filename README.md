# Homestat

A self-hosted home monitoring platform: Devices around the house announce their Sensors over MQTT, and the dashboard shows them. Domain terms are in [GLOSSARY.md](GLOSSARY.md), and the MQTT contract is in [contract/](contract/README.md).

| Folder | What |
| --- | --- |
| `contract/` | The MQTT contract: JSON Schemas and golden examples |
| `backend/` | .NET 10 backend (`Homestat.Api`), its black-box tests, and the Aspire AppHost |
| `dashboard/` | React dashboard, with API types generated from the backend's OpenAPI document |
| `simulator/` | Go simulator of a home full of Devices |
| `deploy/` | Broker configuration |

## Run it

The whole platform, with a simulated home, at http://localhost:8080:

```sh
docker compose --profile simulator up -d --build
```

The dashboard asks for the admin login: username `admin`, password `ADMIN_PASSWORD` (development default `homestat-admin`). Its session cookie is only ever sent over HTTPS or to localhost, so reach it from another machine through HTTPS, such as `tailscale serve`.

Leave out `--profile simulator` to run without it. The broker listens on port 1883: Devices use the username `device`, and the passwords default to development values (see `compose.yaml`).

For development, the Aspire AppHost runs the same broker and database in containers, the backend (http://localhost:5296), the Vite dev server (http://localhost:5297) and the simulator, with logs and traces in the Aspire dashboard:

```sh
cd backend && dotnet run --project src/Homestat.AppHost
```

With the Aspire CLI (`dotnet tool install -g aspire.cli`), `aspire describe` in `backend/` lists every resource with its state and URLs.

## Test it

- `scripts/check.sh` runs every module's checks and tests. The backend tests start Mosquitto and TimescaleDB through Testcontainers, so Docker must be running.
- The Playwright smoke tests run against a running stack: start Compose with the simulator, then `cd dashboard && npx playwright test`. They log in with `HOMESTAT_ADMIN_PASSWORD`, the Compose default unless set. Set `HOMESTAT_URL` to test another address, such as the Vite dev server.
- After changing the backend's API, build it: the build rewrites `backend/src/Homestat.Api/openapi.json`, and the dashboard regenerates its types from it.
