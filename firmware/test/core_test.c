#include "core.h"
#include "unity.h"

void setUp(void) {}
void tearDown(void) {}

static void device_id_is_the_mac_as_lowercase_hex(void) {
    const uint8_t mac[6] = {0xa4, 0xcf, 0x12, 0xb3, 0xc4, 0xd5};
    char id[CORE_DEVICE_ID_LEN + 1];
    core_device_id(mac, id);
    TEST_ASSERT_EQUAL_STRING("a4cf12b3c4d5", id);
}

static void device_id_keeps_leading_zeros_of_each_byte(void) {
    const uint8_t mac[6] = {0x00, 0x0a, 0x01, 0x00, 0x0f, 0x10};
    char id[CORE_DEVICE_ID_LEN + 1];
    core_device_id(mac, id);
    TEST_ASSERT_EQUAL_STRING("000a01000f10", id);
}

int main(void) {
    UNITY_BEGIN();
    RUN_TEST(device_id_is_the_mac_as_lowercase_hex);
    RUN_TEST(device_id_keeps_leading_zeros_of_each_byte);
    return UNITY_END();
}
