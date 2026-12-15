#include "core.h"
#include "unity.h"

#include <stdio.h>
#include <string.h>

void setUp(void) {}
void tearDown(void) {}

// Reads an expected message from test/expected; test/run.sh runs the tests from the firmware folder. The files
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
    TEST_ASSERT_TRUE(core_announce("v0.3.0-2-g1a2b3c4", payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING(expected, payload);
}

// The announce file holds 238 bytes before its newline; the degree sign takes two of them in UTF-8.
static void announce_fits_a_buffer_of_exactly_its_length_plus_nul(void) {
    char payload[239];
    TEST_ASSERT_TRUE(core_announce("v0.3.0-2-g1a2b3c4", payload, sizeof payload));
    TEST_ASSERT_EQUAL_size_t(238, strlen(payload));
}

static void announce_fails_with_nothing_written_when_one_byte_short(void) {
    char payload[238];
    TEST_ASSERT_FALSE(core_announce("v0.3.0-2-g1a2b3c4", payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("", payload);
}

// The longest version the contract allows, 31 characters, as ESP-IDF's app descriptor holds at most.
static void announce_carries_a_version_of_31_characters(void) {
    char payload[512];
    TEST_ASSERT_TRUE(core_announce("v10.20.30-400-g0123456789abcdef", payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING(
        "{\"firmware\":\"v10.20.30-400-g0123456789abcdef\",\"sensors\":[{\"key\":\"sht31\",\"metrics\":["
        "{\"key\":\"temperature\",\"name\":\"Temperature\",\"unit\":\"°C\",\"kind\":\"numeric\",\"interval\":30},"
        "{\"key\":\"humidity\",\"name\":\"Humidity\",\"unit\":\"%\",\"kind\":\"numeric\",\"interval\":30}]}]}",
        payload);
}

static void announce_refuses_a_version_the_contract_does_not_allow(void) {
    const char *versions[] = {"", "v10.20.30-400-g0123456789abcdef0", "v0.3.0\"", "v0.3.0\\", "v0.3.0\n"};
    for (size_t i = 0; i < sizeof versions / sizeof versions[0]; i++) {
        char payload[512] = "untouched";
        TEST_ASSERT_FALSE_MESSAGE(core_announce(versions[i], payload, sizeof payload), versions[i]);
        TEST_ASSERT_EQUAL_STRING("", payload);
    }
}

// The frame's CRC bytes are worked out from the datasheet's CRC-8 (polynomial 0x31, init 0xFF); its own example is
// 0xBEEF giving 0x92.
static void readings_accept_the_datasheet_crc_example(void) {
    const uint8_t frame[6] = {0xbe, 0xef, 0x92, 0xbe, 0xef, 0x92};
    char payload[128];
    TEST_ASSERT_TRUE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("{\"ts\":1796904000000,\"values\":{\"temperature\":85.5,\"humidity\":74.6}}", payload);
}

static void readings_reject_a_bad_temperature_crc(void) {
    const uint8_t frame[6] = {0xbe, 0xef, 0x93, 0xbe, 0xef, 0x92};
    char payload[128];
    TEST_ASSERT_FALSE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("", payload);
}

static void readings_reject_a_bad_humidity_crc(void) {
    const uint8_t frame[6] = {0xbe, 0xef, 0x92, 0xbe, 0xef, 0x93};
    char payload[128];
    TEST_ASSERT_FALSE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("", payload);
}

static void readings_convert_the_lowest_raw_words(void) {
    const uint8_t frame[6] = {0x00, 0x00, 0x81, 0x00, 0x00, 0x81};
    char payload[128];
    TEST_ASSERT_TRUE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("{\"ts\":1796904000000,\"values\":{\"temperature\":-45.0,\"humidity\":0.0}}", payload);
}

static void readings_convert_the_highest_raw_words(void) {
    const uint8_t frame[6] = {0xff, 0xff, 0xac, 0xff, 0xff, 0xac};
    char payload[128];
    TEST_ASSERT_TRUE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("{\"ts\":1796904000000,\"values\":{\"temperature\":130.0,\"humidity\":100.0}}", payload);
}

// 0x41C8 is -0.03 °C, which rounds to zero.
static void readings_write_a_temperature_just_below_zero_as_unsigned_zero(void) {
    const uint8_t frame[6] = {0x41, 0xc8, 0x02, 0x80, 0x00, 0xa2};
    char payload[128];
    TEST_ASSERT_TRUE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING("{\"ts\":1796904000000,\"values\":{\"temperature\":0.0,\"humidity\":50.0}}", payload);
}

// 0x6666 is 25.0 °C and 0x8000 is 50.0 %.
static void readings_match_their_expected_file(void) {
    char expected[128];
    read_expected("readings.json", expected, sizeof expected);
    const uint8_t frame[6] = {0x66, 0x66, 0x93, 0x80, 0x00, 0xa2};
    char payload[128];
    TEST_ASSERT_TRUE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_STRING(expected, payload);
}

// The expected readings are 66 bytes.
static void readings_fit_a_buffer_of_exactly_their_length_plus_nul(void) {
    const uint8_t frame[6] = {0x66, 0x66, 0x93, 0x80, 0x00, 0xa2};
    char payload[67];
    TEST_ASSERT_TRUE(core_readings(frame, 1796904000000, payload, sizeof payload));
    TEST_ASSERT_EQUAL_size_t(66, strlen(payload));
}

static void readings_fail_with_nothing_written_when_one_byte_short(void) {
    const uint8_t frame[6] = {0x66, 0x66, 0x93, 0x80, 0x00, 0xa2};
    char payload[66];
    TEST_ASSERT_FALSE(core_readings(frame, 1796904000000, payload, sizeof payload));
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
    RUN_TEST(announce_carries_a_version_of_31_characters);
    RUN_TEST(announce_refuses_a_version_the_contract_does_not_allow);
    RUN_TEST(readings_accept_the_datasheet_crc_example);
    RUN_TEST(readings_reject_a_bad_temperature_crc);
    RUN_TEST(readings_reject_a_bad_humidity_crc);
    RUN_TEST(readings_convert_the_lowest_raw_words);
    RUN_TEST(readings_convert_the_highest_raw_words);
    RUN_TEST(readings_write_a_temperature_just_below_zero_as_unsigned_zero);
    RUN_TEST(readings_match_their_expected_file);
    RUN_TEST(readings_fit_a_buffer_of_exactly_their_length_plus_nul);
    RUN_TEST(readings_fail_with_nothing_written_when_one_byte_short);
    return UNITY_END();
}
