# Homestat simulator

Brings a fake home to life. Every Device in a YAML home file opens its own MQTT connection and speaks the [contract](../contract/README.md), exactly as the ESP32 firmware will. On connect it registers an `offline` last-will, publishes a retained announce and a retained `online` status, and then publishes Readings. Numeric Metrics publish every 30 s. Boolean Metrics publish on change, plus a 60 s heartbeat.

```sh
SIM_DEVICE_USERNAME=device SIM_DEVICE_PASSWORD=... go run ./cmd/simulator -broker tcp://localhost:1883 -home homes/default.yaml
```

| Setting | Env | Flag | Default |
| --- | --- | --- | --- |
| Home file | `SIM_HOME` | `-home` | `homes/default.yaml` |
| Broker | `SIM_BROKER_URL` | `-broker` | `tcp://localhost:1883` |
| Shared device username | `SIM_DEVICE_USERNAME` | – | empty (anonymous) |
| Shared device password | `SIM_DEVICE_PASSWORD` | – | empty |

- **Stopping.** Ctrl-C or SIGTERM disconnects every Device cleanly, and each one publishes `offline` first. Killing the process (SIGKILL) drops the connections, and the broker fires each Device's last-will.
- **Broker trouble.** A Device that can't reach the broker retries with backoff (1 s doubling to 30 s). After losing its connection, it reconnects and announces itself again.
- **Home files.** [`homes/default.yaml`](homes/default.yaml) documents the format and the default profiles (temperature, humidity, motion, gas, wetness). Device IDs come from the file, so restarting reuses them.

## Layout

- `sim/`: the home definition, profiles, value patterns and Device behaviour, behind a small `Dialer`/`Conn` transport seam.
- `mqttconn/`: the real MQTT transport (Eclipse Paho, MQTT 3.1.1).
- `cmd/simulator/`: the command.

`go test ./...` runs everything. Device behaviour is tested against an in-memory broker with fake time (`testing/synctest`). The MQTT transport is tested against an in-process broker. Every message is checked against the contract schemas.
