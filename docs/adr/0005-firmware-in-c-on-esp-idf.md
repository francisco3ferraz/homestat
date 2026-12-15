# Firmware is C on ESP-IDF

The ESP32 firmware is written in C against ESP-IDF, Espressif's native SDK, and built with `idf.py`. ESP-IDF is itself C and ships the Wi-Fi, SNTP, I²C and MQTT pieces a Device needs, so nothing has to be wrapped or ported. This replaces the "C++" that [ADR 0001](0001-json-schema-mqtt-contract.md) assumed.

## Considered Options

- **Arduino-ESP32**: friendlier libraries, but they are C++, so the firmware would be C++ in practice.
- **PlatformIO over ESP-IDF**: the same C code with a different build tool; `idf.py` is ESP-IDF's own and needs nothing extra.

## Consequences

- JSON messages are small and fixed in shape, so they are built with `snprintf` rather than a JSON library.
- The message-building code is plain C with no ESP-IDF calls, so it is unit-tested on the host, and the messages it produces are validated against `contract/schemas` like the other implementations'.
