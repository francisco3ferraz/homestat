package sim_test

import (
	"context"
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"slices"
	"sync"
	"testing"
	"testing/synctest"
)

const updatable = `
devices:
  - id: a4cf12000001
    name: Kitchen
    firmware: v1.0.0
`

const (
	ota      = "homestat/devices/a4cf12000001/ota"
	announce = "homestat/devices/a4cf12000001/announce"
	status   = "homestat/devices/a4cf12000001/status"
)

// firmwareImage lays out an ESP32 app image as ESP-IDF's esp_app_format.h and esp_app_desc.h give it: the 24-byte
// image header (magic 0xE9, chip ID 0 for the ESP32 at offset 12), the first segment's 8-byte header, then that
// segment, which starts with the 256-byte app descriptor (magic 0xABCD5432, then the 32-byte version at offset 16).
func firmwareImage(version string) []byte {
	image := make([]byte, 24+8+256)
	image[0] = 0xE9
	image[1] = 1 // segment count
	binary.LittleEndian.PutUint32(image[24:], 0x3f400020)
	binary.LittleEndian.PutUint32(image[28:], 256)
	binary.LittleEndian.PutUint32(image[32:], 0xABCD5432)
	copy(image[48:80], version)
	return image
}

func sha256Hex(b []byte) string {
	sum := sha256.Sum256(b)
	return hex.EncodeToString(sum[:])
}

// command is the update command the backend would send for the Release served at path.
func command(path, sha string) []byte {
	return fmt.Appendf(nil, `{"url":"http://backend:8080%s","sha256":"%s"}`, path, sha)
}

// serving answers like an HTTP server running files, in memory, so a download stays inside the synctest bubble.
type serving map[string][]byte

func (s serving) client() *http.Client {
	return &http.Client{Transport: roundTrip(func(r *http.Request) (*http.Response, error) {
		rec := httptest.NewRecorder()
		if body, ok := s[r.URL.Path]; ok && r.Method == http.MethodGet && r.URL.Host == "backend:8080" {
			rec.Write(body)
		} else {
			http.NotFound(rec, r)
		}
		return rec.Result(), nil
	})}
}

type roundTrip func(*http.Request) (*http.Response, error)

func (f roundTrip) RoundTrip(r *http.Request) (*http.Response, error) { return f(r) }

// logs records every log line's level and message.
type logs struct {
	mu    sync.Mutex
	lines []string
}

func (l *logs) Enabled(context.Context, slog.Level) bool { return true }
func (l *logs) WithAttrs([]slog.Attr) slog.Handler       { return l }
func (l *logs) WithGroup(string) slog.Handler            { return l }
func (l *logs) Handle(_ context.Context, r slog.Record) error {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.lines = append(l.lines, r.Level.String()+" "+r.Message)
	return nil
}

func (l *logs) has(line string) bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	return slices.Contains(l.lines, line)
}

// announcedFirmware returns the firmware of each announce among msgs, "" for one that carries none.
func announcedFirmware(t *testing.T, msgs []published) []string {
	t.Helper()
	var out []string
	for _, m := range onTopic(msgs, announce) {
		var a struct{ Firmware string }
		if err := json.Unmarshal(m.Payload, &a); err != nil {
			t.Fatal(err)
		}
		out = append(out, a.Firmware)
	}
	return out
}

// update sends the Device a command and returns what the broker received while the Device acted on it.
func (r *running) update(cmd []byte) []published {
	before := len(r.broker.Messages())
	r.broker.send(ota, cmd)
	synctest.Wait()
	return r.since(before)
}

func TestDeviceSubscribesToItsOwnUpdateCommandsBeforeAnnouncingOnEveryConnect(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, updatable)
		home.mustCall("POST", "/devices/a4cf12000001/kill", "", http.StatusNoContent)
		home.mustCall("POST", "/devices/a4cf12000001/revive", "", http.StatusAccepted)

		// The first connection's announce is message 0. The second's follows the first's announce and online, and the
		// broker's last-will on the kill.
		want := []subscription{{"a4cf12000001", ota, 1, 0}, {"a4cf12000001", ota, 1, 3}}
		if got := home.broker.Subscriptions(); !slices.Equal(got, want) {
			t.Errorf("subscriptions = %+v, want %+v", got, want)
		}
		if got := topics(home.broker.Messages()[3:4]); !slices.Equal(got, []string{announce + ` {"name":"Kitchen","firmware":"v1.0.0","sensors":[]}`}) {
			t.Errorf("first message after reconnecting = %v, want the announce", got)
		}
	})
}

func TestUpdateReconnectsAnnouncingTheImagesVersion(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		image := firmwareImage("v1.1.0-3-gabc1234")
		home := startWith(t, updatable, serving{"/fw/1": image}.client(), quiet)

		got := home.update(command("/fw/1", sha256Hex(image)))

		want := []string{
			status + ` {"state":"offline"}`,
			announce + ` {"name":"Kitchen","firmware":"v1.1.0-3-gabc1234","sensors":[]}`,
			status + ` {"state":"online"}`,
		}
		if !slices.Equal(topics(got), want) {
			t.Fatalf("after the update: %v, want %v", topics(got), want)
		}
		if got[0].ClientID != "broker" {
			t.Errorf("offline published by %q, want the broker's last-will, as for a Device that resets", got[0].ClientID)
		}
		if n := len(home.broker.Dials()); n != 2 {
			t.Errorf("got %d connections, want a reconnect", n)
		}
	})
}

func TestFailedUpdateLeavesTheDeviceAsItWas(t *testing.T) {
	image := firmwareImage("v1.1.0")
	notAnImage := []byte("not firmware")
	for name, tc := range map[string]struct {
		cmd []byte
		log string
	}{
		"SHA-256 mismatch": {command("/fw/1", sha256Hex(firmwareImage("v1.2.0"))), "WARN update failed: SHA-256 mismatch"},
		"download refused": {command("/fw/gone", sha256Hex(image)), "WARN update failed: download"},
		"not an app image": {command("/fw/junk", sha256Hex(notAnImage)), "WARN update failed: not an ESP32 app image"},
	} {
		t.Run(name, func(t *testing.T) {
			synctest.Test(t, func(t *testing.T) {
				log := &logs{}
				home := startWith(t, updatable, serving{"/fw/1": image, "/fw/junk": notAnImage}.client(), slog.New(log))

				if got := home.update(tc.cmd); len(got) != 0 {
					t.Errorf("after the update: %v, want nothing", topics(got))
				}
				if n := len(home.broker.Dials()); n != 1 {
					t.Errorf("got %d connections, want the first one kept", n)
				}
				if !log.has(tc.log) {
					t.Errorf("logs = %v, want %q", log.lines, tc.log)
				}
			})
		})
	}
}

func TestRolledBackUpdateReconnectsAnnouncingTheOldVersionOnce(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		image := firmwareImage("v1.1.0")
		home := startWith(t, updatable, serving{"/fw/1": image}.client(), quiet)

		home.mustCall("POST", "/devices/a4cf12000001/roll-back-next-update", "", http.StatusNoContent)
		rolledBack := home.update(command("/fw/1", sha256Hex(image)))
		updated := home.update(command("/fw/1", sha256Hex(image)))

		if got := announcedFirmware(t, rolledBack); !slices.Equal(got, []string{"v1.0.0"}) {
			t.Errorf("announced %v after the rolled-back update, want a reconnect on the old version", got)
		}
		if got := announcedFirmware(t, updated); !slices.Equal(got, []string{"v1.1.0"}) {
			t.Errorf("announced %v after the next update, want the new version", got)
		}
		home.mustCall("POST", "/devices/a4cf12000099/roll-back-next-update", "", http.StatusNotFound)
	})
}

func TestRollBackWaitsForAnUpdateThatTakes(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		image := firmwareImage("v1.1.0")
		home := startWith(t, updatable, serving{"/fw/1": image}.client(), quiet)

		home.mustCall("POST", "/devices/a4cf12000001/roll-back-next-update", "", http.StatusNoContent)
		home.update(command("/fw/gone", sha256Hex(image)))
		rolledBack := home.update(command("/fw/1", sha256Hex(image)))

		if got := announcedFirmware(t, rolledBack); !slices.Equal(got, []string{"v1.0.0"}) {
			t.Errorf("announced %v, want the update after the failed download rolled back", got)
		}
	})
}
