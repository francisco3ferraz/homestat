#include "update.h"

#include <stdatomic.h>
#include <stdio.h>
#include <string.h>

#include "core.h"
#include "esp_https_ota.h"
#include "esp_log.h"
#include "esp_ota_ops.h"
#include "esp_system.h"
#include "esp_timer.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "mbedtls/sha256.h"

#if !defined(CONFIG_BOOTLOADER_APP_ROLLBACK_ENABLE) || !defined(CONFIG_ESP_HTTPS_OTA_ALLOW_HTTP)
#error "sdkconfig is older than the update settings in sdkconfig.defaults; delete it and build again"
#endif

#define PROVE_WITHIN_MIN 5
#define DOWNLOAD_WITHIN_MIN 10

static const char *TAG = "update";

// Set while this boot's Release still has to prove itself.
static esp_timer_handle_t go_back_timer;

static atomic_bool updating;

static void go_back(void *arg) {
    ESP_LOGE(TAG, "This Release sent no good Reading within %d minutes; restarting into the previous one",
             PROVE_WITHIN_MIN);
    esp_restart();
}

void update_start(void) {
    const esp_partition_t *running = esp_ota_get_running_partition();
    if (esp_ota_get_boot_partition()->address != running->address) {
        // The bootloader leaves the slot it couldn't boot selected. The next update would then get a second record for
        // that slot, and ESP-IDF could read the old one and not see that the new Release still has to prove itself.
        ESP_LOGE(TAG, "The last update can't boot; staying on this Release");
        ESP_ERROR_CHECK(esp_ota_set_boot_partition(running));
        ESP_ERROR_CHECK(esp_ota_mark_app_valid_cancel_rollback());
        return;
    }
    esp_ota_img_states_t state;
    ESP_ERROR_CHECK(esp_ota_get_state_partition(running, &state));
    if (state != ESP_OTA_IMG_PENDING_VERIFY) {
        return;
    }
    ESP_LOGW(TAG, "First boot of this Release; it has %d minutes to get online and send a good Reading",
             PROVE_WITHIN_MIN);
    const esp_timer_create_args_t timer = {.callback = go_back, .name = "go_back"};
    ESP_ERROR_CHECK(esp_timer_create(&timer, &go_back_timer));
    ESP_ERROR_CHECK(esp_timer_start_once(go_back_timer, PROVE_WITHIN_MIN * 60 * 1000000LL));
}

void update_proved(void) {
    if (go_back_timer == NULL) {
        return;
    }
    ESP_ERROR_CHECK(esp_ota_mark_app_valid_cancel_rollback());
    ESP_ERROR_CHECK(esp_timer_stop(go_back_timer));
    ESP_ERROR_CHECK(esp_timer_delete(go_back_timer));
    go_back_timer = NULL;
    ESP_LOGI(TAG, "Online with a good Reading sent: marked this Release valid");
}

// Hashes the slot rather than the download: esp_https_ota keeps the stream to itself, and this also catches a bad
// write.
static esp_err_t hash_slot(const esp_partition_t *slot, size_t len, char hex[CORE_SHA256_HEX_LEN + 1]) {
    mbedtls_sha256_context sha256;
    mbedtls_sha256_init(&sha256);
    ESP_ERROR_CHECK(mbedtls_sha256_starts(&sha256, 0));
    esp_err_t err = ESP_OK;
    uint8_t chunk[1024];
    for (size_t offset = 0; offset < len && err == ESP_OK; offset += sizeof chunk) {
        size_t size = len - offset < sizeof chunk ? len - offset : sizeof chunk;
        err = esp_partition_read(slot, offset, chunk, size);
        if (err == ESP_OK) {
            ESP_ERROR_CHECK(mbedtls_sha256_update(&sha256, chunk, size));
        }
    }
    uint8_t digest[CORE_SHA256_HEX_LEN / 2];
    ESP_ERROR_CHECK(mbedtls_sha256_finish(&sha256, digest));
    mbedtls_sha256_free(&sha256);
    for (size_t i = 0; i < sizeof digest; i++) {
        snprintf(&hex[2 * i], 3, "%02x", digest[i]);
    }
    return err;
}

// Returns whether the Release is in the other slot and set to boot next.
static bool install(const core_update_t *update) {
    const esp_partition_t *slot = esp_ota_get_next_update_partition(NULL);
    ESP_LOGI(TAG, "Downloading %s into %s", update->url, slot->label);
    const esp_http_client_config_t http = {
        .url = update->url,
        .timeout_ms = 10000,
        // esp_https_ota retries a read that times out forever; this ends it when the backend has gone away.
        .keep_alive_enable = true,
    };
    const esp_https_ota_config_t config = {.http_config = &http, .partition.staging = slot};
    esp_https_ota_handle_t ota;
    esp_err_t err = esp_https_ota_begin(&config, &ota);
    if (err != ESP_OK) {
        ESP_LOGE(TAG, "Refused the update: the download didn't start (%s)", esp_err_to_name(err));
        return false;
    }
    // A backend that hangs with the connection open would otherwise keep the Device from taking any later update.
    const int64_t deadline = esp_timer_get_time() + DOWNLOAD_WITHIN_MIN * 60 * 1000000LL;
    do {
        err = esp_https_ota_perform(ota);
    } while (err == ESP_ERR_HTTPS_OTA_IN_PROGRESS && esp_timer_get_time() < deadline);
    if (err != ESP_OK) {
        ESP_LOGE(TAG, "Refused the update: the download failed (%s)", esp_err_to_name(err));
        esp_https_ota_abort(ota);
        return false;
    }
    int len = esp_https_ota_get_image_len_read(ota);
    ESP_LOGI(TAG, "Downloaded %d bytes; checking their SHA-256", len);
    char sha256[CORE_SHA256_HEX_LEN + 1];
    err = hash_slot(slot, len, sha256);
    if (err != ESP_OK) {
        ESP_LOGE(TAG, "Refused the update: reading it back failed (%s)", esp_err_to_name(err));
        esp_https_ota_abort(ota);
        return false;
    }
    if (strcmp(sha256, update->sha256) != 0) {
        ESP_LOGE(TAG, "Refused the update: its SHA-256 is %s, but the command says %s", sha256, update->sha256);
        esp_https_ota_abort(ota);
        return false;
    }
    ESP_LOGI(TAG, "The SHA-256 matches");
    // Also checks that the image is one the bootloader can boot, before switching to its slot.
    err = esp_https_ota_finish(ota);
    if (err != ESP_OK) {
        ESP_LOGE(TAG, "Refused the update: the image isn't bootable (%s)", esp_err_to_name(err));
        return false;
    }
    return true;
}

static void run_update(void *arg) {
    if (install(arg)) {
        ESP_LOGI(TAG, "Restarting into the new Release");
        esp_restart();
    }
    atomic_store(&updating, false);
    vTaskDelete(NULL);
}

void update_on_command(const char *data, int data_len, int total_len) {
    if (atomic_load(&updating)) {
        ESP_LOGW(TAG, "Ignored an update command: an update is already downloading");
        return;
    }
    // Static: the task reads it, and no command changes it while the task runs.
    static core_update_t update;
    if (data_len < total_len) {
        ESP_LOGE(TAG, "Refused an update command: %d bytes is too long", total_len);
        return;
    }
    if (!core_update(data, data_len, &update)) {
        ESP_LOGE(TAG, "Refused an update command: malformed, or its URL is longer than %d characters: %.*s",
                 CORE_UPDATE_URL_MAX_LEN, data_len, data);
        return;
    }
    atomic_store(&updating, true);
    if (xTaskCreate(run_update, "update", 8192, &update, 5, NULL) != pdPASS) {
        ESP_LOGE(TAG, "Refused the update: not enough memory to start it");
        atomic_store(&updating, false);
    }
}
