# The MQTT contract is JSON Schema, shared by three languages

The backend (.NET), the simulator (Go) and the firmware (C on ESP32, see [ADR 0005](0005-firmware-in-c-on-esp-idf.md)) all speak the same MQTT contract, and no language's types can be the source of truth for the others. The contract lives in `contract/` as a topic list, JSON Schemas and golden example messages. Each side writes its own types by hand and validates them against the schemas and examples in tests. The dashboard never speaks MQTT; it gets its types from the backend's OpenAPI.

## Considered Options

- **AsyncAPI + codegen**: heavier tooling, and the C side would still be hand-written.
- **Shared C# library**: only works if every client is .NET, which the Go simulator and C firmware are not.
