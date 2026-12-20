# Homestat

A self-hosted home monitoring platform. ESP32 Devices around the house report temperature, humidity and other Readings over MQTT. A backend on an old laptop stores them, sends Notifications on WhatsApp when something needs attention, and serves a dashboard reached over Tailscale.

- **Devices discover themselves.** A Device announces its Sensors and Metrics when it connects, and shows up as Unassigned until it is placed in a Room. When it announces a Metric in a different unit or kind from the one the home already has, the Admin resolves the Metric Conflict.
- **Live and past Readings.** The Overview shows every Room's latest Readings as they arrive. A Device's page charts each Metric over the last hour, day, week or month. Raw Readings are kept for 30 days and Hourly Summaries for good.
- **Alerts on WhatsApp.** Alert Rules watch a Metric in some Rooms or on one Device, optionally for a while, with reminders while an Alert stays Firing. The Persons subscribed to a Room get a Notification on WhatsApp through CallMeBot when an Alert fires and resolves, and Admins also hear when a Device goes offline. Every Notification is logged with its delivery status.
- **Comparisons.** The Compare page sets two to five months, Seasons or years side by side for one Metric in each Room, by the Room each Device was in at the time.
- **Firmware updates over the air.** The Admin uploads a Firmware Release and rolls it out to one Test Device first. When that passes, the other Devices can be updated from the dashboard, and a Release that fails is rolled back by the Device itself.
- **A simulated home** of fake Devices, for development, the end-to-end tests and trying it out.

![The Overview: each Room's latest Readings](docs/images/overview.png)

![A Device's page: the history of each Metric it reports](docs/images/device-history.png)

![The Compare page: one Metric in each Room, this November against last November](docs/images/compare.png)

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

## Docs

| Doc | Covers |
| --- | --- |
| [docs/architecture.md](docs/architecture.md) | The parts and how they talk, a Reading's path, where each feature lives, and the known limitations |
| [GLOSSARY.md](GLOSSARY.md) | What each domain term means: Device, Reading, Rollout, Placement… |
| [docs/adr/](docs/adr/) | Why the big decisions went the way they did |
| [docs/deploy.md](docs/deploy.md) | Setting up the laptop it runs on, Tailscale, and adding each Person for WhatsApp |
| [contract/README.md](contract/README.md) | Every MQTT topic and message Devices and the backend exchange |
| [backend/README.md](backend/README.md) | The backend's projects, its tests and the rule for migrations |
| [dashboard/README.md](dashboard/README.md) | Where dashboard code goes |
| [dashboard/e2e/README.md](dashboard/e2e/README.md) | Running one end-to-end spec, and screenshotting a page |
| [firmware/README.md](firmware/README.md) | Installing ESP-IDF, wiring the SHT31, flashing a Device, and building and debugging Firmware Releases |
| [simulator/README.md](simulator/README.md) | The simulated home and its control API for making Devices misbehave |
| [CODING_STANDARDS.md](CODING_STANDARDS.md) | The judgement calls a review checks |
| [AGENTS.md](AGENTS.md) | Instructions for coding agents; `CLAUDE.md` imports it |

| Folder | What |
| --- | --- |
| `contract/` | The MQTT contract: JSON Schemas and golden examples |
| `backend/` | .NET 10 backend (`Homestat.Api`), the Rule Engine, their tests, and the Aspire AppHost |
| `dashboard/` | React dashboard, with API types generated from the backend's OpenAPI document |
| `simulator/` | Go simulator of a home full of Devices |
| `firmware/` | ESP32 Device firmware in C on ESP-IDF, flashed over USB once and then updated from the dashboard |
| `deploy/` | Broker configuration |
| `scripts/` | The checks, the end-to-end run, and `device.sh` to inspect one Device on the dev stack |
| `docs/` | Architecture, deploy notes, ADRs, and the README's screenshots |
