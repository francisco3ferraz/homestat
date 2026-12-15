#include "core.h"

#include <stdio.h>

void core_device_id(const uint8_t mac[6], char id[CORE_DEVICE_ID_LEN + 1]) {
    snprintf(id, CORE_DEVICE_ID_LEN + 1, "%02x%02x%02x%02x%02x%02x", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
}

void core_topics(const char id[CORE_DEVICE_ID_LEN + 1], core_topics_t *topics) {
    snprintf(topics->announce, CORE_TOPIC_SIZE, "homestat/devices/%s/announce", id);
    snprintf(topics->readings, CORE_TOPIC_SIZE, "homestat/devices/%s/readings", id);
    snprintf(topics->status, CORE_TOPIC_SIZE, "homestat/devices/%s/status", id);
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

static const char ANNOUNCE[] =
    "{\"sensors\":[{\"key\":\"sht31\",\"metrics\":["
    "{\"key\":\"temperature\",\"name\":\"Temperature\",\"unit\":\"°C\",\"kind\":\"numeric\",\"interval\":30},"
    "{\"key\":\"humidity\",\"name\":\"Humidity\",\"unit\":\"%\",\"kind\":\"numeric\",\"interval\":30}]}]}";

bool core_announce(char *buf, size_t size) { return write_whole(buf, size, snprintf(buf, size, "%s", ANNOUNCE)); }
