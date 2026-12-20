# Homestat simulator

Brings a fake home to life. Every Device in a YAML home file opens its own MQTT connection and speaks the [contract](../contract/README.md), exactly as the ESP32 firmware will. On connect it registers an `offline` last-will, publishes a retained announce (with the Firmware Release version its home file gives it, if any) and a retained `online` status, and then publishes Readings. Numeric Metrics publish every 30 s. Boolean Metrics publish on change, plus a 60 s heartbeat.

```sh
SIM_DEVICE_USERNAME=device SIM_DEVICE_PASSWORD=... go run ./cmd/simulator -broker tcp://localhost:1883 -home homes/default.yaml
```

| Setting | Env | Flag | Default |
| --- | --- | --- | --- |
| Home file | `SIM_HOME` | `-home` | `homes/default.yaml` |
| Broker | `SIM_BROKER_URL` | `-broker` | `tcp://localhost:1883` |
| Shared device username | `SIM_DEVICE_USERNAME` | – | empty (anonymous) |
| Shared device password | `SIM_DEVICE_PASSWORD` | – | empty |
| Control API address | `SIM_CONTROL_ADDR` | `-control` | `localhost:8081` |

- **Stopping.** Ctrl-C or SIGTERM disconnects every Device cleanly, and each one publishes `offline` first. Killing the process (SIGKILL) drops the connections, and the broker fires each Device's last-will.
- **Broker trouble.** A Device that can't reach the broker retries with backoff (1 s doubling to 30 s). After losing its connection, it reconnects and announces itself again.
- **Updates.** Every Device subscribes to its own `ota` topic on each connect, before it announces. Given an update command, it downloads the URL and checks the image's SHA-256. It then reads the version from the image's app descriptor, drops its connection as a resetting board does (so the broker publishes its last-will) and reconnects announcing that version. A failed download, a SHA-256 mismatch or a file that isn't an ESP32 app image is logged and leaves the Device as it was. The new version lasts until the simulator restarts.
- **Home files.** [`homes/default.yaml`](homes/default.yaml) documents the format and the default profiles (temperature, humidity, motion, gas, wetness). Device IDs come from the file, so restarting reuses them.

## Control API

A small HTTP API makes the home misbehave on demand. It has no login, so it listens on `localhost` by default. Under Compose it is published on `127.0.0.1:8081`. Errors come back as plain text: 400 for a bad body, 404 for an unknown Device, Sensor or Metric, and 409 when the Device is in the wrong state (killing one already down, say).

| Call | Does |
| --- | --- |
| `GET /devices` | Lists every Device: its `state` (`connecting`, `online`, `killed` or `disconnected`), its Sensors, and each Metric's unit, kind, last published `value` and, during an anomaly, `anomalyUntil`. |
| `POST /devices/{id}/metrics/{key}/anomaly` | Overrides a Metric for a while, then lets it return to its baseline. The Device publishes at once when the anomaly starts and when it ends. `{"value": 35, "duration": "2m"}` holds a value. `{"curve": [21, 35, 21], "duration": "2m"}` spreads the values evenly over the duration and joins them with straight lines; the Device publishes at each of them, as well as on its usual interval. A boolean Metric takes a `value` only, such as `{"value": true, "duration": "30s"}` for motion or gas. |
| `POST /devices/{id}/kill` | Drops the connection abruptly, so the broker publishes the last-will. |
| `POST /devices/{id}/disconnect` | Publishes `offline`, then disconnects cleanly. |
| `POST /devices/{id}/revive` | Reconnects a killed or disconnected Device, which announces itself and goes online. Answers 202, since connecting happens in the background. |
| `POST /devices/{id}/sensors` | Adds a Sensor, written as in a home file: `{"key": "mq2", "metrics": [{"profile": "gas"}]}`. The Device announces again, then reports the new Metrics. |
| `DELETE /devices/{id}/sensors/{key}` | Removes a Sensor. The Device announces again and stops reporting its Metrics. |
| `PATCH /devices/{id}/metrics/{key}` | Announces a different `unit` or `kind` for a Metric, to raise a Metric Conflict: `{"unit": "°F"}`, `{"kind": "boolean"}` or `{"kind": "numeric", "unit": "lux"}`. A new kind restarts the Metric as a steady signal at 0 (or false). |
| `POST /devices/{id}/roll-back-next-update` | Makes the Device's next update roll back, as a real one does when the new Firmware Release fails its health check: once the download and its SHA-256 check succeed, it reconnects announcing its old version. Only that one update rolls back; a download that fails first doesn't use it up. |

A killed or disconnected Device keeps its changes and announces them when revived. Changes last until the simulator restarts.

```sh
curl -X POST localhost:8081/devices/02a0c1000002/metrics/gas/anomaly -d '{"value": true, "duration": "2m"}'
```

## Layout

- `sim/`: the home definition, profiles, value patterns, Device behaviour and the control API, behind a small `Dialer`/`Conn` transport seam.
- `mqttconn/`: the real MQTT transport (Eclipse Paho, MQTT 3.1.1).
- `cmd/simulator/`: the command.

`go test ./...` runs everything. Device behaviour and the control API are tested against an in-memory broker with fake time (`testing/synctest`): control tests call the API and check what the broker received. There, updates download from an HTTP handler served in memory, since real sockets don't belong in a synctest bubble. The MQTT transport is tested against an in-process broker, including one update downloaded from a real HTTP server. Every message is checked against the contract schemas.
