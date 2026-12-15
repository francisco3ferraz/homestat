#pragma once

// The firmware's pure logic. It makes no ESP-IDF calls, so the host tests build it with plain gcc.

#include <stdint.h>

#define CORE_DEVICE_ID_LEN 12

// Writes the Device ID for a MAC address: 12 lowercase hex digits, no separators, then a NUL.
void core_device_id(const uint8_t mac[6], char id[CORE_DEVICE_ID_LEN + 1]);
