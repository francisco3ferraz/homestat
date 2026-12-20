package sim

import (
	"bytes"
	"context"
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"time"
	"unicode/utf8"

	"github.com/francisco3ferraz/homestat/contract"
)

// update acts on an update command as the firmware does: it downloads the image, checks its SHA-256, reads its
// version and restarts into it. Anything that goes wrong leaves the Device as it was.
func (d *device) update(ctx context.Context, payload []byte) {
	if err := contract.Validate(contract.OTA, payload); err != nil {
		d.log.Warn("update failed: invalid command", "err", err)
		return
	}
	var cmd struct {
		URL    string `json:"url"`
		SHA256 string `json:"sha256"`
	}
	if err := json.Unmarshal(payload, &cmd); err != nil {
		panic(err) // the schema has just accepted it
	}
	d.log.Info("update: downloading", "url", cmd.URL)
	image, err := download(ctx, d.downloads, cmd.URL)
	if err != nil {
		d.log.Warn("update failed: download", "url", cmd.URL, "err", err)
		return
	}
	sum := sha256.Sum256(image)
	if got := hex.EncodeToString(sum[:]); got != cmd.SHA256 {
		d.log.Warn("update failed: SHA-256 mismatch", "want", cmd.SHA256, "got", got)
		return
	}
	version, err := appVersion(image)
	if err != nil {
		d.log.Warn("update failed: not an ESP32 app image", "err", err)
		return
	}
	if d.rollBackNextUpdate {
		d.rollBackNextUpdate = false
		d.log.Info("update: rolling back, as the control API asked", "version", version, "back_to", d.spec.Firmware)
	} else {
		d.spec.Firmware = version
		d.log.Info("update: restarting into the new Firmware Release", "version", version)
	}
	d.restart()
}

// restart drops the connection as a resetting board does, so the broker publishes the last-will, and reconnects at once.
func (d *device) restart() {
	if err := d.conn.Kill(); err != nil {
		d.log.Warn("kill failed", "err", err)
	}
	d.conn, d.state, d.retryAt = nil, connecting, time.Time{}
}

func download(ctx context.Context, client *http.Client, url string) ([]byte, error) {
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
	if err != nil {
		return nil, err
	}
	resp, err := client.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return nil, fmt.Errorf("%s answered %s", url, resp.Status)
	}
	return io.ReadAll(resp.Body)
}

// An ESP32 app image (ESP-IDF's esp_app_format.h and esp_app_desc.h) starts with a 24-byte image header, then the
// first segment's 8-byte header, then that segment, which starts with the app descriptor. The descriptor holds the
// version `git describe` gave at build time, in a 32-byte NUL-terminated field.
const (
	imageMagic       = 0xE9
	esp32ChipID      = 0x0000
	chipIDOffset     = 12
	descriptorOffset = 24 + 8
	descriptorMagic  = 0xABCD5432
	versionOffset    = descriptorOffset + 16
	versionSize      = 32
)

func appVersion(image []byte) (string, error) {
	if len(image) < versionOffset+versionSize ||
		image[0] != imageMagic ||
		binary.LittleEndian.Uint16(image[chipIDOffset:]) != esp32ChipID ||
		binary.LittleEndian.Uint32(image[descriptorOffset:]) != descriptorMagic {
		return "", errors.New("no ESP32 image header and app descriptor")
	}
	field := image[versionOffset : versionOffset+versionSize]
	n := bytes.IndexByte(field, 0)
	if n <= 0 || !utf8.Valid(field[:n]) {
		return "", errors.New("the app descriptor holds no version")
	}
	return string(field[:n]), nil
}
