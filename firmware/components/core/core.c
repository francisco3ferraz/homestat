#include "core.h"

#include <stdio.h>

void core_device_id(const uint8_t mac[6], char id[CORE_DEVICE_ID_LEN + 1]) {
    snprintf(id, CORE_DEVICE_ID_LEN + 1, "%02x%02x%02x%02x%02x%02x", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
}
