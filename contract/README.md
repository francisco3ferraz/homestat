# Homestat MQTT contract

Every Device, whether it is real ESP32 firmware or the Go simulator, speaks this contract to the broker. The backend ingests it. It is defined here, in one place, as JSON Schemas plus golden example messages (see [ADR 0001](../docs/adr/0001-json-schema-mqtt-contract.md)). Each side writes its own types by hand and tests them against these files.

## Device ID

A Device's stable ID is its MAC address as 12 lowercase hex digits, without separators: `a4cf12b3c4d5`. The Device uses it as its MQTT client ID too, so the broker ACL can confine each Device to its own namespace.

## Topics

All topics live under `homestat/devices/<id>/`:

| Topic | Schema | Retained | QoS | When |
| --- | --- | --- | --- | --- |
| `homestat/devices/<id>/announce` | [`announce.schema.json`](schemas/announce.schema.json) | yes | 1 | On every connect, and again whenever the Device's Sensors change. The latest announce replaces the previous Sensor list and Firmware Release version. |
| `homestat/devices/<id>/readings` | [`readings.schema.json`](schemas/readings.schema.json) | no | 0 | Numeric Metrics every `interval` seconds (default 30). Boolean Metrics on change, plus a heartbeat every `interval` seconds (default 60). One message may carry several Metrics. |
| `homestat/devices/<id>/status` | [`status.schema.json`](schemas/status.schema.json) | yes | 1 | `{"state":"online"}` right after connecting. `{"state":"offline"}` is registered as the MQTT last-will (retained), so the broker publishes it on an abrupt disconnect. A Device that disconnects cleanly publishes it itself first. |
| `homestat/devices/<id>/ota` | [`ota.schema.json`](schemas/ota.schema.json) | no | 1 | Published only by the backend, to tell the Device to update: `{"url": "...", "sha256": "<64 lowercase hex>"}`. The Device downloads the image from `url`, refuses it unless its SHA-256 matches, boots it and reconnects, announcing the new version. A command sent while the Device is offline is lost. |

On connect, a Device does four things in this order:

1. It registers its last-will when it connects.
2. It subscribes to its own `ota` topic at QoS 1, before anything tells the backend it is there to update.
3. It publishes the announce.
4. It publishes `online`.

## Rules the schemas can't express

- A Metric key appears at most once per Device, across all its Sensors. Readings are keyed by Metric key alone.
- A readings message should only carry Metric keys the Device has announced.
- Numeric Metrics must carry a `unit`. Boolean Metrics must not, because a yes/no value has no unit. A Metric Conflict compares unit and kind, so "no unit" is a deliberate value, not a missing field.
- Values are normalized on the Device: physical units for numeric Metrics, `true`/`false` for boolean ones, never raw ADC counts.
- `ts` is the Device's clock, in Unix epoch milliseconds. The backend also records its own receive time.

## Credentials

All Devices share one MQTT username and password. The broker lets that credential publish only its own `announce`, `status` and `readings`, and read only its own `ota`, its own being the topics under its client ID. So no client using it can send a Device an update. The backend has its own credential: it reads every Device topic, and may publish on any Device's `ota` and `announce`. It uses `announce` only to send an empty retained message when a Device is forgotten, which deletes the retained announce so the broker can't replay it. Subscribers must ignore empty messages.

## Golden examples

`examples/valid/<kind>/*.json` must validate against `schemas/<kind>.schema.json`, and every file in `examples/invalid/<kind>/` must be rejected. `go test ./...` in this folder checks both. Other implementations (the backend's ingestion, the firmware's update commands) should run the same examples.
