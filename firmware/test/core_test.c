#include "core.h"
#include "unity.h"

#include <stdio.h>
#include <string.h>

void setUp(void) {}
void tearDown(void) {}

// Reads an expected message from test/expected; scripts/check.sh runs the tests from the firmware folder. The files
// end with a newline, as every text file in the repo does, which the message itself doesn't carry.
static void read_expected(const char *name, char *buf, size_t size) {
    char path[64];
    snprintf(path, sizeof path, "test/expected/%s", name);
    FILE *f = fopen(path, "rb");
    if (f == NULL) {
        TEST_FAIL_MESSAGE(path);
    }
    size_t n = fread(buf, 1, size - 1, f);
    TEST_ASSERT_TRUE_MESSAGE(feof(f), "expected file larger than the test's buffer");
    fclose(f);
    TEST_ASSERT_TRUE_MESSAGE(n > 0 && buf[n - 1] == '\n', "expected file must end with one newline");
    buf[n - 1] = '\0';
}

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

static void topics_live_under_the_device_id(void) {
    core_topics_t topics;
    core_topics("a4cf12b3c4d5", &topics);
    TEST_ASSERT_EQUAL_STRING("homestat/devices/a4cf12b3c4d5/announce", topics.announce);
    TEST_ASSERT_EQUAL_STRING("homestat/devices/a4cf12b3c4d5/readings", topics.readings);
    TEST_ASSERT_EQUAL_STRING("homestat/devices/a4cf12b3c4d5/status", topics.status);
}

static void online_status_matches_its_expected_file(void) {
    char expected[64];
    read_expected("status-online.json", expected, sizeof expected);
    char payload[64];
    TEST_ASSERT_TRUE(core_status(CORE_ONLINE, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING(expected, payload);
}

static void offline_status_matches_its_expected_file(void) {
    char expected[64];
    read_expected("status-offline.json", expected, sizeof expected);
    char payload[64];
    TEST_ASSERT_TRUE(core_status(CORE_OFFLINE, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING(expected, payload);
}

static void status_fits_a_buffer_of_exactly_its_length_plus_nul(void) {
    char payload[19];
    TEST_ASSERT_TRUE(core_status(CORE_ONLINE, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("{\"state\":\"online\"}", payload);
}

static void status_fails_with_nothing_written_when_one_byte_short(void) {
    char payload[18];
    TEST_ASSERT_FALSE(core_status(CORE_ONLINE, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("", payload);
}

static void announce_matches_its_expected_file(void) {
    char expected[512];
    read_expected("announce.json", expected, sizeof expected);
    char payload[512];
    TEST_ASSERT_TRUE(core_announce(payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING(expected, payload);
}

// The announce file holds 207 bytes before its newline; the degree sign takes two of them in UTF-8.
static void announce_fits_a_buffer_of_exactly_its_length_plus_nul(void) {
    char payload[208];
    TEST_ASSERT_TRUE(core_announce(payload, sizeof payload));
    TEST_ASSERT_EQUAL_size_t(207, strlen(payload));
}

static void announce_fails_with_nothing_written_when_one_byte_short(void) {
    char payload[207];
    TEST_ASSERT_FALSE(core_announce(payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("", payload);
}

int main(void) {
    UNITY_BEGIN();
    RUN_TEST(device_id_is_the_mac_as_lowercase_hex);
    RUN_TEST(device_id_keeps_leading_zeros_of_each_byte);
    RUN_TEST(topics_live_under_the_device_id);
    RUN_TEST(online_status_matches_its_expected_file);
    RUN_TEST(offline_status_matches_its_expected_file);
    RUN_TEST(status_fits_a_buffer_of_exactly_its_length_plus_nul);
    RUN_TEST(status_fails_with_nothing_written_when_one_byte_short);
    RUN_TEST(announce_matches_its_expected_file);
    RUN_TEST(announce_fits_a_buffer_of_exactly_its_length_plus_nul);
    RUN_TEST(announce_fails_with_nothing_written_when_one_byte_short);
    return UNITY_END();
}
