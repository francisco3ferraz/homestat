# Homestat

A self-hosted home monitoring platform: Devices around the house announce their Sensors over MQTT, and the dashboard shows them. Domain terms are in [GLOSSARY.md](GLOSSARY.md), and the MQTT contract is in [contract/](contract/README.md).

| Folder | What |
| --- | --- |
| `contract/` | The MQTT contract: JSON Schemas and golden examples |
| `backend/` | .NET 10 backend (`Homestat.Api`), its black-box tests, and the Aspire AppHost |
| `dashboard/` | React dashboard, with API types generated from the backend's OpenAPI document |
| `simulator/` | Go simulator of a home full of Devices |
| `firmware/` | ESP32 Device firmware in C on ESP-IDF, flashed over USB once and then updated from the dashboard |
| `deploy/` | Broker configuration |
| `docs/` | [Deploy notes](docs/deploy.md) for the old laptop it runs on, reached over Tailscale, and ADRs |

## Run it

The whole platform, with a simulated home, at http://localhost:8080. Compose takes its credentials from `.env`, so copy the template and fill in its passwords, `DEVICE_BACKEND_URL` and `HOME_TIMEZONE` first; set `NOTIFIER_CHANNEL=console` to log Notifications instead of sending WhatsApp:

```sh
cp .env.example .env
docker compose --profile simulator up -d --build
```

The dashboard asks for the admin login: username `admin`, password `ADMIN_PASSWORD`. Its session cookie is only ever sent over HTTPS or to localhost, so reach it from another machine through HTTPS, such as `tailscale serve`.

Leave out `--profile simulator` to run without it. The broker listens on port 1883: Devices use the username `device` and `MQTT_DEVICE_PASSWORD`. To run it for real, see [docs/deploy.md](docs/deploy.md).

For development, the Aspire AppHost runs the same broker and database in containers, the backend (http://localhost:5296), the Vite dev server (http://localhost:5297) and the simulator, with logs and traces in the Aspire dashboard:

```sh
cd backend && dotnet run --project src/Homestat.AppHost
```

With the Aspire CLI (`dotnet tool install -g aspire.cli`), `aspire describe` in `backend/` lists every resource with its state and URLs.

## Test it

- `scripts/check.sh` runs every module's checks and tests. The backend tests start Mosquitto and TimescaleDB through Testcontainers, so Docker must be running. The firmware's checks need ESP-IDF; see [firmware/README.md](firmware/README.md).
- `scripts/e2e.sh` runs the Playwright smoke tests against a throwaway Compose stack with the simulator and the console Notifier, using its own credentials. To run them against a stack already up, `cd dashboard && npx playwright test` with `HOMESTAT_ADMIN_PASSWORD` set to its `ADMIN_PASSWORD`. Set `HOMESTAT_URL` to test another address, such as the Vite dev server.
- After changing the backend's API, build it: the build rewrites `backend/src/Homestat.Api/openapi.json`, and the dashboard regenerates its types from it.
