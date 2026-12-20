# How Homestat fits together

Homestat watches one home. Devices in its Rooms report Readings over MQTT, the backend stores them and decides what to tell whom, and the Admin uses the dashboard to see the home and change its settings. Everything except the Devices runs on one machine, the laptop described in [deploy.md](deploy.md). The words in **bold** are defined in [GLOSSARY.md](../GLOSSARY.md).

## The parts

| Part | What it is | Talks to |
| --- | --- | --- |
| **Devices** | ESP32 boards running the [firmware](../firmware/README.md), each with an SHT31 for temperature and humidity | The broker over MQTT, and the backend over HTTP to download a **Firmware Release** |
| Simulator | A Go program that plays a whole home of fake Devices ([simulator/README.md](../simulator/README.md)), for development and the end-to-end tests | The broker over MQTT, exactly as a Device does |
| Broker | Mosquitto (`deploy/mosquitto/`), port 1883 | Devices and the simulator with the shared `device` login, the backend with its own `backend` login |
| Backend | .NET 10, `Homestat.Api` ([backend/README.md](../backend/README.md)), port 8080 | The broker over MQTT, the database, CallMeBot over HTTPS, and the dashboard over REST and SSE |
| Database | PostgreSQL 17 with TimescaleDB | Only the backend |
| Dashboard | React, built into the backend's image and served by it ([dashboard/README.md](../dashboard/README.md)) | The backend: REST under `/api` and the event stream at `/api/events` |

Devices and the backend never call each other directly except for one download: everything else goes through the broker. The topics and messages are the [MQTT contract](../contract/README.md), written as JSON Schemas that the backend, the simulator and the firmware each test against ([ADR 0001](adr/0001-json-schema-mqtt-contract.md)). The dashboard never speaks MQTT; its types are generated from the backend's OpenAPI document, `backend/src/Homestat.Api/openapi.json`.

## A Reading's path

```mermaid
sequenceDiagram
    participant D as Device
    participant M as Broker
    participant B as Backend
    participant DB as TimescaleDB
    participant UI as Dashboard

    D->>M: announce (retained): Sensors, Metrics, Firmware Release
    D->>M: status online (retained; offline is its last-will)
    M->>B: announce, status
    B->>DB: Device discovered, Metrics defined or a Metric Conflict raised
    B-->>UI: device-discovered over /api/events
    loop every 30 s
        D->>M: readings
        M->>B: readings
        B->>B: drop it unless it validates against the contract
        B->>DB: store the Readings, by the backend's receive time
        B->>B: Alert Rules judge them
        B-->>UI: readings-received over /api/events
    end
    Note over B,DB: every hour: summarize finished hours into Hourly Summaries, drop raw Readings older than 30 days
    UI->>B: GET /api/readings/history, /api/comparisons
    B->>DB: raw Readings for recent ranges, Hourly Summaries beyond them
```

1. On connecting, a Device registers its `offline` last-will, subscribes to its own `ota` topic, and publishes a retained announce and `online` status. The backend discovers it as an **Unassigned Device** until the Admin places it in a **Room**.
2. Each readings message is checked against the contract's schema; one that fails is logged as "Dropped invalid …" and goes no further. Readings of a **Metric** whose Metric Conflict is open are stored but held: they neither fire nor resolve an **Alert**.
3. Readings are stored in a TimescaleDB hypertable split by the backend's receive time, not the Device's clock ([ADR 0004](adr/0004-readings-split-by-receive-time.md)). Each hour the backend summarizes the hours that are over into **Hourly Summaries** and drops raw Readings older than 30 days.
4. The dashboard loads the whole home over REST once, then follows the event stream (SSE at `/api/events`). Each event announces a change that the matching REST call already shows, so the dashboard can update in place, and refetch everything when it gets `resync`.

The broker replays every retained announce and status when the backend subscribes. The backend treats those replays as old news: it updates what it stores but decides nothing from them, since the Device didn't say it now.

## Where each feature lives

Backend folders are under `backend/src/Homestat.Api/`; dashboard ones under `dashboard/src/features/`.

| Feature | Backend | Dashboard | How it works |
| --- | --- | --- | --- |
| Devices, Rooms and **Placements** | `Devices/`, `Rooms/` | `devices/`, `rooms/`, `overview/` | A whole Device is placed in a Room ([ADR 0003](adr/0003-device-level-room-placement.md)). Each move is recorded as a Placement, so a Reading keeps counting for the Room it was received in ([ADR 0007](adr/0007-readings-count-for-the-room-at-the-time.md)). `PresenceMonitor` marks a Device offline after 2 minutes of silence and tells the **Admins** after 5 more. |
| Metrics and Metric Conflicts | `Metrics/` | `metrics/` | A Metric is defined, with its unit and kind, by the first Device that announces it; a Device announcing another unit or kind raises a Metric Conflict for the Admin to resolve. |
| Readings and history | `Readings/` | `devices/` (Device detail) | A range of up to 24 hours within the last 30 days comes from raw Readings, a longer or older one from Hourly Summaries. |
| **Alert Rules** and Alerts | `Alerts/`, and the pure Rule Engine in `backend/src/Homestat.RuleEngine` | `alerts/` | Every Reading goes through `AlertService`, which asks the Rule Engine what changes; `AlertTicker` lets time pass for durations and reminders while no Reading arrives. A **Device Rule** replaces a **Room Rule** on the same Metric for its Device. |
| Persons and **Notifications** | `Persons/`, `Notifications/` | `persons/` | An Alert firing, resolving or reminding, a Device long offline, or a Rollout's outcome queues one Notification per recipient. `NotificationDispatcher` sends them through the configured Notifier, CallMeBot's WhatsApp API or the console log, and retries with backoff ([ADR 0002](adr/0002-whatsapp-via-callmebot.md)). |
| **Comparisons** | `Comparisons/` | `compare/` | Built from Hourly Summaries, by the Room of each Placement and the home's timezone (`HOME_TIMEZONE`), over two to five **Periods**. |
| **Firmware Releases** and **Rollouts** | `Firmware/` | `firmware/` | The Admin uploads a Release; a Rollout sends its **Test Device** an update command on its `ota` topic. The Device downloads the image over HTTP from `DEVICE_BACKEND_URL` with a one-time token, checks its SHA-256 and restarts into it ([ADR 0006](adr/0006-ota-trusts-the-home-network.md)). `RolloutMonitor` passes or fails it by the version the Device announces and whether it stays online. The firmware side is in [firmware/README.md](../firmware/README.md#update-over-the-air). |
| System status | `Status/` | `status/` | Whether the backend reaches the broker and the database, how the Notification queue is doing, and the backend's version. |
| Admin Login | `Access/` | `dashboard/src/app/` | One cookie login, username `admin`, password `ADMIN_PASSWORD`. |

The firmware is C on ESP-IDF ([ADR 0005](adr/0005-firmware-in-c-on-esp-idf.md)).

## Known limitations

These are known and accepted; none is a bug to rediscover.

- **One Device per Room is assumed.** When two Devices in one Room report the same Metric, a Comparison averages their Hourly Summaries together and says nothing about it. Placements can't be viewed, corrected or backdated, and an hour in which a Device moved counts wholly for the Room it was in when the hour began.
- **Adopting a Device's unit doesn't convert the past.** Resolving a Metric Conflict by adopting the Device's unit changes the Metric's unit, but the Hourly Summaries already kept stay in the old one. A long history chart or a Comparison that spans the change mixes units. While a conflict is open, a Comparison leaves out that Device's Readings of the Metric.
- **Nothing notices a dead Sensor.** The firmware skips a Reading when its SHT31 doesn't answer. With nothing else to report, the Device goes quiet and is marked offline after 2 minutes, even though it is still connected, which looks the same as a lost connection. A Device whose other Sensors still report stays online, and nothing flags the missing Metric. When a Room goes quiet, check its charts and the Device's serial log.
- **Readings aren't buffered.** A Reading due while a Device is disconnected is dropped, so a Wi-Fi outage leaves a gap in its charts ([firmware/README.md](../firmware/README.md)).
- **Only online Devices are updated.** The backend refuses to update an offline Device, and an update command sent to a Device that has just dropped off is lost, not queued. If the Wi-Fi drops during the download, the Device reconnects and announces its old version, which fails the Rollout; a failed Release is never rolled out again. To retry, build and upload the next Release, or the same code under a new commit. Releases can't be deleted.
- **Timezones must be whole hours from UTC.** Hourly Summaries start on the UTC hour, so in a timezone such as India's (UTC+5:30) a Comparison's days would start half an hour off. Other pages show times in the browser's timezone, not the home's.
- **Old firmware needs one last USB flash.** A Device whose firmware predates over-the-air updates can't be updated from the dashboard; see [The last USB flash](../firmware/README.md#the-last-usb-flash).
- **The home network is trusted.** MQTT is plain, and Firmware Releases are checked by SHA-256 but not signed ([ADR 0006](adr/0006-ota-trusts-the-home-network.md)).
