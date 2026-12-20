#include "core.h"

#include <inttypes.h>
#include <stdio.h>
#include <string.h>

void core_device_id(const uint8_t mac[6], char id[CORE_DEVICE_ID_LEN + 1]) {
    snprintf(id, CORE_DEVICE_ID_LEN + 1, "%02x%02x%02x%02x%02x%02x", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
}

void core_topics(const char id[CORE_DEVICE_ID_LEN + 1], core_topics_t *topics) {
    snprintf(topics->announce, CORE_TOPIC_SIZE, "homestat/devices/%s/announce", id);
    snprintf(topics->readings, CORE_TOPIC_SIZE, "homestat/devices/%s/readings", id);
    snprintf(topics->status, CORE_TOPIC_SIZE, "homestat/devices/%s/status", id);
    snprintf(topics->ota, CORE_TOPIC_SIZE, "homestat/devices/%s/ota", id);
}

typedef struct {
    const char *next;
    const char *end;
} json_cursor_t;

static void skip_space(json_cursor_t *json) {
    while (json->next < json->end &&
           (*json->next == ' ' || *json->next == '\t' || *json->next == '\r' || *json->next == '\n')) {
        json->next++;
    }
}

// Steps over c, and any space before it, if it comes next.
static bool take(json_cursor_t *json, char c) {
    skip_space(json);
    if (json->next == json->end || *json->next != c) {
        return false;
    }
    json->next++;
    return true;
}

// Reads a string of printable ASCII without escapes, whole or not at all.
static bool take_string(json_cursor_t *json, char *buf, size_t size) {
    if (!take(json, '"')) {
        return false;
    }
    size_t len = 0;
    for (; json->next < json->end && *json->next != '"'; json->next++) {
        char c = *json->next;
        if (c <= ' ' || c > '~' || c == '\\' || len + 1 == size) {
            return false;
        }
        buf[len++] = c;
    }
    buf[len] = '\0';
    return take(json, '"');
}

bool core_update(const char *json, size_t len, core_update_t *update) {
    json_cursor_t cursor = {json, json + len};
    update->url[0] = '\0';
    update->sha256[0] = '\0';
    if (!take(&cursor, '{')) {
        return false;
    }
    do {
        char key[sizeof "sha256"];
        if (!take_string(&cursor, key, sizeof key) || !take(&cursor, ':')) {
            return false;
        }
        bool taken = false;
        if (strcmp(key, "url") == 0 && update->url[0] == '\0') {
            taken = take_string(&cursor, update->url, sizeof update->url);
        } else if (strcmp(key, "sha256") == 0 && update->sha256[0] == '\0') {
            taken = take_string(&cursor, update->sha256, sizeof update->sha256);
        }
        if (!taken) {
            return false;
        }
    } while (take(&cursor, ','));
    if (!take(&cursor, '}')) {
        return false;
    }
    skip_space(&cursor);
    return cursor.next == cursor.end &&
           (strncmp(update->url, "http://", 7) == 0 || strncmp(update->url, "https://", 8) == 0) &&
           strspn(update->sha256, "0123456789abcdef") == CORE_SHA256_HEX_LEN;
}

static bool write_whole(char *buf, size_t size, int written) {
    if (written < 0 || (size_t)written >= size) {
        buf[0] = '\0';
        return false;
    }
    return true;
}

bool core_status(core_state_t state, char *buf, size_t size) {
    return write_whole(buf, size,
                       snprintf(buf, size, "{\"state\":\"%s\"}", state == CORE_ONLINE ? "online" : "offline"));
}

static bool allowed_version(const char *firmware) {
    size_t len = strlen(firmware);
    if (len == 0 || len > CORE_FIRMWARE_MAX_LEN) {
        return false;
    }
    for (size_t i = 0; i < len; i++) {
        unsigned char c = (unsigned char)firmware[i];
        if (c < 0x20 || c == '"' || c == '\\') {
            return false;
        }
    }
    return true;
}

bool core_announce(const char *firmware, char *buf, size_t size) {
    if (!allowed_version(firmware)) {
        buf[0] = '\0';
        return false;
    }
    return write_whole(
        buf, size,
        snprintf(
            buf, size,
            "{\"firmware\":\"%s\",\"sensors\":[{\"key\":\"sht31\",\"metrics\":["
            "{\"key\":\"temperature\",\"name\":\"Temperature\",\"unit\":\"°C\",\"kind\":\"numeric\",\"interval\":%d},"
            "{\"key\":\"humidity\",\"name\":\"Humidity\",\"unit\":\"%%\",\"kind\":\"numeric\",\"interval\":%d}]}]}",
            firmware, CORE_READINGS_INTERVAL_S, CORE_READINGS_INTERVAL_S));
}

// The SHT31's CRC-8 over one big-endian word: polynomial 0x31, initial value 0xFF.
static uint8_t sht31_crc(const uint8_t word[2]) {
    uint8_t crc = 0xff;
    for (int i = 0; i < 2; i++) {
        crc ^= word[i];
        for (int bit = 0; bit < 8; bit++) {
            crc = (crc & 0x80) ? (uint8_t)((crc << 1) ^ 0x31) : (uint8_t)(crc << 1);
        }
    }
    return crc;
}

bool core_readings(const uint8_t frame[6], int64_t ts_ms, char *buf, size_t size) {
    if (sht31_crc(&frame[0]) != frame[2] || sht31_crc(&frame[3]) != frame[5]) {
        buf[0] = '\0';
        return false;
    }
    // The SHT31 datasheet's conversions from the raw 16-bit words.
    double temperature = -45.0 + 175.0 * ((frame[0] << 8) | frame[1]) / 65535.0;
    double humidity = 100.0 * ((frame[3] << 8) | frame[4]) / 65535.0;
    // printf writes a negative value that rounds to zero as -0.0, which the dashboard would show as is.
    if (temperature > -0.05 && temperature < 0.0) {
        temperature = 0.0;
    }
    return write_whole(buf, size,
                       snprintf(buf, size, "{\"ts\":%" PRId64 ",\"values\":{\"temperature\":%.1f,\"humidity\":%.1f}}",
                                ts_ms, temperature, humidity));
}
