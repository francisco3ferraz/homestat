#include "core.h"
#include "esp_log.h"
#include "esp_mac.h"

static const char *TAG = "homestat";

void app_main(void) {
    uint8_t mac[6];
    ESP_ERROR_CHECK(esp_read_mac(mac, ESP_MAC_WIFI_STA));
    char id[CORE_DEVICE_ID_LEN + 1];
    core_device_id(mac, id);
    ESP_LOGI(TAG, "Device ID %s", id);
}
