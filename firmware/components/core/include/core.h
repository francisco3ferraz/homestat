#pragma once

// The firmware's pure logic. It makes no ESP-IDF calls, so the host tests build it with plain gcc.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define CORE_DEVICE_ID_LEN 12

// Writes the Device ID for a MAC address: 12 lowercase hex digits, no separators, then a NUL.
void core_device_id(const uint8_t mac[6], char id[CORE_DEVICE_ID_LEN + 1]);

// Sized for the longest: "homestat/devices/" + Device ID + "/readings" + NUL.
#define CORE_TOPIC_SIZE (17 + CORE_DEVICE_ID_LEN + 9 + 1)

typedef struct {
    char announce[CORE_TOPIC_SIZE];
    char readings[CORE_TOPIC_SIZE];
    char status[CORE_TOPIC_SIZE];
    char ota[CORE_TOPIC_SIZE];
} core_topics_t;

// Writes a Device's four topics, homestat/devices/<id>/announce, .../readings, .../status and .../ota.
void core_topics(const char id[CORE_DEVICE_ID_LEN + 1], core_topics_t *topics);

#define CORE_UPDATE_URL_MAX_LEN 255
#define CORE_SHA256_HEX_LEN 64

typedef struct {
    char url[CORE_UPDATE_URL_MAX_LEN + 1];
    char sha256[CORE_SHA256_HEX_LEN + 1];
} core_update_t;

// Reads an update command of len bytes, {"url":"...","sha256":"<64 lowercase hex>"}. Returns false, leaving update
// unspecified, for anything else: a field missing, repeated or unknown, a URL that isn't http or https or is longer
// than CORE_UPDATE_URL_MAX_LEN, or a backslash escape, which the URLs the backend sends never need.
bool core_update(const char *json, size_t len, core_update_t *update);

typedef enum { CORE_OFFLINE, CORE_ONLINE } core_state_t;

// The payload builders write a NUL-terminated JSON message into buf. When it doesn't fit they return false and leave
// buf empty, never a truncated message.

// Writes the status payload, {"state":"online"} or {"state":"offline"}.
bool core_status(core_state_t state, char *buf, size_t size);

// How often the Device publishes a Reading, as its announce tells the backend.
#define CORE_READINGS_INTERVAL_S 30

// The longest Firmware Release version the contract allows, as ESP-IDF's app descriptor holds at most.
#define CORE_FIRMWARE_MAX_LEN 31

// Writes the announce: the version of the Firmware Release the Device runs, the SHT31 Sensor with the temperature
// (°C) and humidity (%) Metrics, both every CORE_READINGS_INTERVAL_S, and no name, so the Admin names the Device when
// placing it in a Room. Also returns false, leaving buf empty, for a version the contract doesn't allow: empty,
// longer than CORE_FIRMWARE_MAX_LEN, or holding a quote, backslash or control character, which would need escaping.
bool core_announce(const char *firmware, char *buf, size_t size);

// Writes a readings payload of temperature (°C) and humidity (%), to one decimal place, from a raw SHT31 frame
// (temperature word, its CRC, humidity word, its CRC) read at ts_ms, Unix epoch milliseconds. Also returns false,
// leaving buf empty, when either CRC is wrong.
bool core_readings(const uint8_t frame[6], int64_t ts_ms, char *buf, size_t size);
