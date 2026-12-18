#include <stdlib.h>
#include <string.h>
#include <sys/time.h>

#include "core.h"
#include "driver/i2c_master.h"
#include "esp_app_desc.h"
#include "esp_event.h"
#include "esp_log.h"
#include "esp_mac.h"
#include "esp_netif.h"
#include "esp_netif_sntp.h"
#include "esp_wifi.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "mqtt_client.h"
#include "nvs_flash.h"
#include "update.h"

static const char *TAG = "homestat";

// Wi-Fi takes a value that fills its field exactly without a NUL, so the limits are the field sizes.
_Static_assert(sizeof(CONFIG_HOMESTAT_WIFI_SSID) - 1 <= sizeof(((wifi_sta_config_t *)0)->ssid),
               "CONFIG_HOMESTAT_WIFI_SSID is longer than 32 bytes");
_Static_assert(sizeof(CONFIG_HOMESTAT_WIFI_PASSWORD) - 1 <= sizeof(((wifi_sta_config_t *)0)->password),
               "CONFIG_HOMESTAT_WIFI_PASSWORD is longer than 64 bytes");

static core_topics_t topics;
static char announce[256];
static char online[32];
static char offline[32];

// The values are checked at startup, not at build time, so the checks can still build a clone without them.
static bool config_complete(void) {
    const struct {
        const char *name;
        const char *value;
    } required[] = {
        {"CONFIG_HOMESTAT_WIFI_SSID", CONFIG_HOMESTAT_WIFI_SSID},
        {"CONFIG_HOMESTAT_WIFI_PASSWORD", CONFIG_HOMESTAT_WIFI_PASSWORD},
        {"CONFIG_HOMESTAT_BROKER_URI", CONFIG_HOMESTAT_BROKER_URI},
        {"CONFIG_HOMESTAT_DEVICE_PASSWORD", CONFIG_HOMESTAT_DEVICE_PASSWORD},
    };
    bool complete = true;
    for (size_t i = 0; i < sizeof required / sizeof required[0]; i++) {
        if (required[i].value[0] == '\0') {
            ESP_LOGE(TAG, "%s is empty: set it in firmware/sdkconfig.secrets, delete sdkconfig and flash again",
                     required[i].name);
            complete = false;
        }
    }
    return complete;
}

// Reconnects after every drop, forever, so a router reboot heals without anyone touching the Device.
static void on_wifi(void *arg, esp_event_base_t base, int32_t event_id, void *data) {
    if (event_id == WIFI_EVENT_STA_DISCONNECTED) {
        ESP_LOGW(TAG, "Wi-Fi disconnected (reason %d); reconnecting", ((wifi_event_sta_disconnected_t *)data)->reason);
    }
    ESP_ERROR_CHECK(esp_wifi_connect());
}

static void start_wifi(void) {
    // NVS holds only Wi-Fi's own cache. Data an earlier firmware or partition layout left there can make it unreadable,
    // and erasing it loses nothing.
    esp_err_t err = nvs_flash_init();
    if (err == ESP_ERR_NVS_NO_FREE_PAGES || err == ESP_ERR_NVS_NEW_VERSION_FOUND) {
        ESP_LOGW(TAG, "Erasing NVS (%s)", esp_err_to_name(err));
        ESP_ERROR_CHECK(nvs_flash_erase());
        err = nvs_flash_init();
    }
    ESP_ERROR_CHECK(err);
    ESP_ERROR_CHECK(esp_netif_init());
    ESP_ERROR_CHECK(esp_event_loop_create_default());
    esp_netif_create_default_wifi_sta();
    wifi_init_config_t init = WIFI_INIT_CONFIG_DEFAULT();
    ESP_ERROR_CHECK(esp_wifi_init(&init));
    ESP_ERROR_CHECK(esp_event_handler_register(WIFI_EVENT, WIFI_EVENT_STA_START, on_wifi, NULL));
    ESP_ERROR_CHECK(esp_event_handler_register(WIFI_EVENT, WIFI_EVENT_STA_DISCONNECTED, on_wifi, NULL));
    wifi_config_t config = {0};
    memcpy(config.sta.ssid, CONFIG_HOMESTAT_WIFI_SSID, sizeof(CONFIG_HOMESTAT_WIFI_SSID) - 1);
    memcpy(config.sta.password, CONFIG_HOMESTAT_WIFI_PASSWORD, sizeof(CONFIG_HOMESTAT_WIFI_PASSWORD) - 1);
    ESP_ERROR_CHECK(esp_wifi_set_mode(WIFI_MODE_STA));
    ESP_ERROR_CHECK(esp_wifi_set_config(WIFI_IF_STA, &config));
    ESP_ERROR_CHECK(esp_wifi_start());
}

static void on_mqtt(void *arg, esp_event_base_t base, int32_t event_id, void *data) {
    esp_mqtt_client_handle_t client = ((esp_mqtt_event_handle_t)data)->client;
    switch (event_id) {
    case MQTT_EVENT_CONNECTED:
        ESP_LOGI(TAG, "Connected to the broker");
        // Subscribe first: the backend may send an update as soon as it sees the Device online. Then announce: it must
        // know the Device's Sensors before that too.
        if (esp_mqtt_client_subscribe_single(client, topics.ota, 1) < 0 ||
            esp_mqtt_client_publish(client, topics.announce, announce, 0, 1, 1) < 0 ||
            esp_mqtt_client_publish(client, topics.status, online, 0, 1, 1) < 0) {
            // A failed subscribe leaves the connection up, so drop it: the client reconnects and this runs again.
            ESP_LOGE(TAG, "Subscribing to updates or publishing the announce and online failed");
            ESP_ERROR_CHECK(esp_mqtt_client_disconnect(client));
        }
        break;
    case MQTT_EVENT_DATA: {
        // The one subscription is to updates. A message too long for the client's buffer comes in parts; the first is
        // enough to refuse it.
        const esp_mqtt_event_t *message = data;
        if (message->current_data_offset == 0) {
            update_on_command(message->data, message->data_len, message->total_data_len);
        }
        break;
    }
    case MQTT_EVENT_DISCONNECTED:
        ESP_LOGW(TAG, "Disconnected from the broker; reconnecting");
        break;
    }
}

// The client's automatic reconnect retries the broker forever, and connects again whenever Wi-Fi comes back.
static esp_mqtt_client_handle_t start_mqtt(const char *id) {
    const esp_mqtt_client_config_t config = {
        .broker.address.uri = CONFIG_HOMESTAT_BROKER_URI,
        .credentials =
            {
                .username = "device",
                .client_id = id,
                .authentication.password = CONFIG_HOMESTAT_DEVICE_PASSWORD,
            },
        .session.last_will =
            {
                .topic = topics.status,
                .msg = offline,
                .qos = 1,
                .retain = 1,
            },
    };
    esp_mqtt_client_handle_t client = esp_mqtt_client_init(&config);
    if (client == NULL) {
        ESP_LOGE(TAG, "The MQTT client rejected its configuration; check CONFIG_HOMESTAT_BROKER_URI");
        abort();
    }
    ESP_ERROR_CHECK(esp_mqtt_client_register_event(client, ESP_EVENT_ANY_ID, on_mqtt, NULL));
    ESP_ERROR_CHECK(esp_mqtt_client_start(client));
    return client;
}

// The SHT31's single-shot, high-repeatability measurement without clock stretching.
static const uint8_t SHT31_MEASURE[2] = {0x24, 0x00};

static i2c_master_dev_handle_t start_sht31(void) {
    const i2c_master_bus_config_t bus_config = {
        .i2c_port = -1,
        .sda_io_num = CONFIG_HOMESTAT_I2C_SDA,
        .scl_io_num = CONFIG_HOMESTAT_I2C_SCL,
        .clk_source = I2C_CLK_SRC_DEFAULT,
        .glitch_ignore_cnt = 7,
        .flags.enable_internal_pullup = true,
    };
    i2c_master_bus_handle_t bus;
    ESP_ERROR_CHECK(i2c_new_master_bus(&bus_config, &bus));
    const i2c_device_config_t sht31_config = {
        .dev_addr_length = I2C_ADDR_BIT_LEN_7,
        .device_address = 0x44,
        .scl_speed_hz = 100000,
    };
    i2c_master_dev_handle_t sht31;
    ESP_ERROR_CHECK(i2c_master_bus_add_device(bus, &sht31_config, &sht31));
    return sht31;
}

static esp_err_t read_sht31(i2c_master_dev_handle_t sht31, uint8_t frame[6]) {
    esp_err_t err = i2c_master_transmit(sht31, SHT31_MEASURE, sizeof SHT31_MEASURE, 100);
    if (err != ESP_OK) {
        return err;
    }
    // The SHT31 NACKs a read until the measurement is done, at most 15 ms later.
    vTaskDelay(pdMS_TO_TICKS(20));
    return i2c_master_receive(sht31, frame, 6, 100);
}

typedef struct {
    esp_mqtt_client_handle_t client;
    i2c_master_dev_handle_t sht31;
} readings_task_t;

static void publish_readings(void *arg) {
    const readings_task_t *task = arg;
    // A Reading before the clock is set would be dated 1970. Until then the Device sends nothing, so the backend
    // shows it Offline after 2 minutes; the warning says why over serial.
    esp_err_t err;
    while ((err = esp_netif_sntp_sync_wait(pdMS_TO_TICKS(60000))) == ESP_ERR_TIMEOUT) {
        ESP_LOGW(TAG, "Clock still not set from pool.ntp.org; holding Readings");
    }
    ESP_ERROR_CHECK(err);
    ESP_LOGI(TAG, "Clock set; publishing a Reading every %d s", CORE_READINGS_INTERVAL_S);
    TickType_t wake = xTaskGetTickCount();
    for (;;) {
        struct timeval now;
        gettimeofday(&now, NULL);
        uint8_t frame[6];
        esp_err_t sht31_err = read_sht31(task->sht31, frame);
        char payload[128];
        if (sht31_err != ESP_OK) {
            ESP_LOGE(TAG, "Skipped a Reading: the SHT31 did not answer (%s)", esp_err_to_name(sht31_err));
        } else if (!core_readings(frame, (int64_t)now.tv_sec * 1000 + now.tv_usec / 1000, payload, sizeof payload)) {
            ESP_LOGE(TAG, "Skipped a Reading: the SHT31 frame failed its CRC check");
        } else if (esp_mqtt_client_publish(task->client, topics.readings, payload, 0, 0, 0) < 0) {
            // At QoS 0 the client keeps nothing to resend, so a Reading due while disconnected is dropped.
            ESP_LOGW(TAG, "Dropped a Reading: the broker connection is down");
        } else {
            update_proved();
        }
        vTaskDelayUntil(&wake, pdMS_TO_TICKS(CORE_READINGS_INTERVAL_S * 1000));
    }
}

void app_main(void) {
    update_start();
    uint8_t mac[6];
    ESP_ERROR_CHECK(esp_read_mac(mac, ESP_MAC_WIFI_STA));
    char id[CORE_DEVICE_ID_LEN + 1];
    core_device_id(mac, id);
    ESP_LOGI(TAG, "Device ID %s", id);
    if (!config_complete()) {
        return;
    }
    core_topics(id, &topics);
    // ESP-IDF sets the version from `git describe` when it builds the firmware.
    const char *firmware = esp_app_get_description()->version;
    ESP_LOGI(TAG, "Running Firmware Release %s", firmware);
    // The buffers are sized for these messages with the longest version the contract allows, so a failure is a bug
    // in the firmware itself, or a version the contract doesn't allow.
    if (!core_announce(firmware, announce, sizeof announce) || !core_status(CORE_ONLINE, online, sizeof online) ||
        !core_status(CORE_OFFLINE, offline, sizeof offline)) {
        ESP_LOGE(TAG, "A message buffer is too small, or the version %s isn't one the contract allows", firmware);
        abort();
    }
    start_wifi();
    esp_sntp_config_t sntp = ESP_NETIF_SNTP_DEFAULT_CONFIG("pool.ntp.org");
    ESP_ERROR_CHECK(esp_netif_sntp_init(&sntp));
    // Static: the readings task keeps using it after app_main returns.
    static readings_task_t task;
    task.sht31 = start_sht31();
    task.client = start_mqtt(id);
    // The announce and online go out on connect from the MQTT task; only Readings wait for the clock.
    if (xTaskCreate(publish_readings, "readings", 4096, &task, 5, NULL) != pdPASS) {
        ESP_LOGE(TAG, "Could not start the readings task");
        abort();
    }
}
