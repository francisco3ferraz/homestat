package sim_test

import (
	"context"
	"encoding/json"
	"log/slog"
	"net/http"
	"slices"
	"testing"
	"testing/synctest"
	"time"

	"github.com/francisco3ferraz/homestat/simulator/sim"
)

const kitchen = `
devices:
  - id: a4cf12000001
    name: Kitchen
    sensors:
      - key: dht11
        metrics:
          - profile: temperature
          - profile: humidity
      - key: pir
        metrics:
          - profile: motion
`

var (
	creds = sim.Credentials{Username: "device", Password: "s3cret"}
	quiet = slog.New(slog.DiscardHandler)
)

func TestDeviceAnnouncesAndGoesOnlineOnConnect(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		broker := newFakeBroker(t)
		ctx, cancel := context.WithCancel(t.Context())
		done := make(chan struct{})
		go func() { sim.New(mustLoad(t, kitchen), broker, creds, http.DefaultClient, quiet).Run(ctx); close(done) }()
		synctest.Wait()

		dials := broker.Dials()
		if len(dials) != 1 {
			t.Fatalf("got %d connections, want 1", len(dials))
		}
		d := dials[0]
		if d.ClientID != "a4cf12000001" || d.Username != "device" || d.Password != "s3cret" {
			t.Errorf("dial options = %+v", d)
		}
		wantWill := sim.Message{Topic: "homestat/devices/a4cf12000001/status", Payload: []byte(`{"state":"offline"}`), Retained: true}
		if d.Will.Topic != wantWill.Topic || string(d.Will.Payload) != string(wantWill.Payload) || !d.Will.Retained {
			t.Errorf("will = %+v, want %+v", d.Will, wantWill)
		}

		msgs := broker.Messages()
		if len(msgs) < 2 {
			t.Fatalf("got %d messages, want announce and status first", len(msgs))
		}
		announce, status := msgs[0], msgs[1]
		if announce.Topic != "homestat/devices/a4cf12000001/announce" || !announce.Retained {
			t.Errorf("first message = %s retained=%v, want retained announce", announce.Topic, announce.Retained)
		}
		var got struct {
			Name    string
			Sensors []struct {
				Key     string
				Metrics []struct {
					Key, Name, Unit, Kind string
					Interval              int
				}
			}
		}
		if err := json.Unmarshal(announce.Payload, &got); err != nil {
			t.Fatal(err)
		}
		if got.Name != "Kitchen" || len(got.Sensors) != 2 || got.Sensors[0].Key != "dht11" || got.Sensors[1].Key != "pir" {
			t.Errorf("announce = %s", announce.Payload)
		}
		temp := got.Sensors[0].Metrics[0]
		if temp.Key != "temperature" || temp.Unit != "°C" || temp.Kind != "numeric" || temp.Interval != 30 {
			t.Errorf("temperature metric = %+v", temp)
		}
		motion := got.Sensors[1].Metrics[0]
		if motion.Key != "motion" || motion.Kind != "boolean" || motion.Interval != 60 {
			t.Errorf("motion metric = %+v", motion)
		}
		if status.Topic != "homestat/devices/a4cf12000001/status" || !status.Retained || string(status.Payload) != `{"state":"online"}` {
			t.Errorf("second message = %s %s retained=%v, want retained online status", status.Topic, status.Payload, status.Retained)
		}

		cancel()
		<-done
	})
}

func TestDeviceAnnouncesTheFirmwareReleaseItsHomeFileGives(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		broker := newFakeBroker(t)
		ctx, cancel := context.WithCancel(t.Context())
		done := make(chan struct{})
		home := mustLoad(t, `
devices:
  - {id: a4cf12000001, name: Kitchen, firmware: v0.3.0-2-g1a2b3c4}
  - {id: a4cf12000002, name: Hallway}
`)
		go func() { sim.New(home, broker, creds, http.DefaultClient, quiet).Run(ctx); close(done) }()
		synctest.Wait()

		for id, want := range map[string]string{
			"a4cf12000001": `{"name":"Kitchen","firmware":"v0.3.0-2-g1a2b3c4","sensors":[]}`,
			"a4cf12000002": `{"name":"Hallway","sensors":[]}`,
		} {
			announces := onTopic(broker.Messages(), "homestat/devices/"+id+"/announce")
			if len(announces) != 1 || string(announces[0].Payload) != want {
				t.Errorf("%s announced %d times, first %s; want once, %s", id, len(announces), firstPayload(announces), want)
			}
		}
		cancel()
		<-done
	})
}

func firstPayload(msgs []published) string {
	if len(msgs) == 0 {
		return "nothing"
	}
	return string(msgs[0].Payload)
}

func readingsOf(t *testing.T, msgs []published, deviceID string) []reading {
	t.Helper()
	var out []reading
	for _, m := range onTopic(msgs, "homestat/devices/"+deviceID+"/readings") {
		var r reading
		if err := json.Unmarshal(m.Payload, &r); err != nil {
			t.Fatal(err)
		}
		if m.Retained {
			t.Errorf("readings must not be retained")
		}
		r.At = m.At
		out = append(out, r)
	}
	return out
}

type reading struct {
	TS     int64          `json:"ts"`
	Values map[string]any `json:"values"`
	At     time.Time      `json:"-"`
}

// runFor must be called inside a synctest bubble, where d passes instantly.
func runFor(t *testing.T, home sim.Home, d time.Duration) *fakeBroker {
	t.Helper()
	broker := newFakeBroker(t)
	ctx, cancel := context.WithCancel(t.Context())
	done := make(chan struct{})
	go func() { sim.New(home, broker, creds, http.DefaultClient, quiet).Run(ctx); close(done) }()
	time.Sleep(d)
	synctest.Wait()
	cancel()
	<-done
	return broker
}

func TestNumericMetricsPublishEvery30Seconds(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		start := time.Now()
		home := mustLoad(t, `
devices:
  - id: a4cf12000002
    name: Bedroom
    sensors:
      - key: dht11
        metrics:
          - profile: temperature
          - profile: humidity
`)
		broker := runFor(t, home, 95*time.Second)

		got := readingsOf(t, broker.Messages(), "a4cf12000002")
		var offsets []time.Duration
		for _, r := range got {
			offsets = append(offsets, r.At.Sub(start))
			if r.TS != r.At.UnixMilli() {
				t.Errorf("ts = %d, want the device clock %d", r.TS, r.At.UnixMilli())
			}
			for _, key := range []string{"temperature", "humidity"} {
				if _, ok := r.Values[key].(float64); !ok {
					t.Errorf("reading at %v: %s = %v, want a number", r.At.Sub(start), key, r.Values[key])
				}
			}
		}
		want := []time.Duration{0, 30 * time.Second, 60 * time.Second, 90 * time.Second}
		if !slices.Equal(offsets, want) {
			t.Errorf("readings published at %v, want %v", offsets, want)
		}
	})
}

func TestBooleanMetricWithoutChangesPublishesA60SecondHeartbeat(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		start := time.Now()
		home := mustLoad(t, `
devices:
  - id: a4cf12000003
    name: Boiler room
    sensors:
      - key: mq2
        metrics:
          - profile: gas
`)
		broker := runFor(t, home, 150*time.Second)

		var offsets []time.Duration
		for _, r := range readingsOf(t, broker.Messages(), "a4cf12000003") {
			offsets = append(offsets, r.At.Sub(start))
			if r.Values["gas"] != false {
				t.Errorf("gas = %v, want false", r.Values["gas"])
			}
		}
		want := []time.Duration{0, 60 * time.Second, 120 * time.Second}
		if !slices.Equal(offsets, want) {
			t.Errorf("readings published at %v, want %v", offsets, want)
		}
	})
}

func TestBooleanMetricPublishesOnChangePlusHeartbeat(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := mustLoad(t, `
devices:
  - id: a4cf12000004
    name: Hallway
    sensors:
      - key: pir
        metrics:
          - profile: motion
            pattern: {type: random, rate: 60, hold: 20s}
`)
		broker := runFor(t, home, 2*time.Hour)

		got := readingsOf(t, broker.Messages(), "a4cf12000004")
		changes := 0
		for i, r := range got {
			v, ok := r.Values["motion"].(bool)
			if !ok {
				t.Fatalf("motion = %v, want a boolean", r.Values["motion"])
			}
			if i == 0 {
				continue
			}
			prev := got[i-1]
			gap := r.At.Sub(prev.At)
			switch {
			case v != prev.Values["motion"]:
				changes++
				if !v && gap != 20*time.Second {
					t.Errorf("motion held true for %v, want 20s", gap)
				}
			case gap != 60*time.Second:
				t.Errorf("unchanged motion published %v after the previous one, want a 60s heartbeat", gap)
			}
			if gap > 60*time.Second {
				t.Errorf("motion silent for %v, longer than the 60s heartbeat", gap)
			}
		}
		if changes < 60 {
			t.Errorf("saw %d motion changes in 2h at a rate of 60/h, want at least 60", changes)
		}
	})
}

func TestStoppingPublishesOfflineThenDisconnectsCleanly(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		broker := runFor(t, mustLoad(t, kitchen), 10*time.Second)

		msgs := broker.Messages()
		last := msgs[len(msgs)-1]
		if last.Topic != "homestat/devices/a4cf12000001/status" || string(last.Payload) != `{"state":"offline"}` || !last.Retained {
			t.Errorf("last message = %s %s retained=%v, want retained offline status", last.Topic, last.Payload, last.Retained)
		}
		if last.ClientID != "a4cf12000001" {
			t.Errorf("offline was published by %q, want the device itself (a clean disconnect, not the last-will)", last.ClientID)
		}
		if !broker.allClosed() {
			t.Errorf("connection left open after Run returned")
		}
	})
}

func TestDeviceRetriesUntilTheBrokerAcceptsIt(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		start := time.Now()
		broker := newFakeBroker(t)
		broker.refuse = 3
		ctx, cancel := context.WithCancel(t.Context())
		done := make(chan struct{})
		go func() { sim.New(mustLoad(t, kitchen), broker, creds, http.DefaultClient, quiet).Run(ctx); close(done) }()
		time.Sleep(time.Minute)
		synctest.Wait()

		var attempts []time.Duration
		for _, d := range broker.Dials() {
			attempts = append(attempts, d.At.Sub(start))
		}
		want := []time.Duration{0, time.Second, 3 * time.Second, 7 * time.Second}
		if !slices.Equal(attempts, want) {
			t.Errorf("connection attempts at %v, want backoff %v", attempts, want)
		}
		if len(onTopic(broker.Messages(), "homestat/devices/a4cf12000001/announce")) != 1 {
			t.Errorf("device did not announce once connected")
		}
		cancel()
		<-done
	})
}

func TestDeviceReconnectsAndReannouncesAfterLosingTheBroker(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		broker := newFakeBroker(t)
		ctx, cancel := context.WithCancel(t.Context())
		done := make(chan struct{})
		go func() { sim.New(mustLoad(t, kitchen), broker, creds, http.DefaultClient, quiet).Run(ctx); close(done) }()
		time.Sleep(10 * time.Second)
		broker.dropAll()
		time.Sleep(10 * time.Second)
		synctest.Wait()

		if n := len(broker.Dials()); n != 2 {
			t.Errorf("got %d connections, want a reconnect after the drop", n)
		}
		msgs := broker.Messages()
		if n := len(onTopic(msgs, "homestat/devices/a4cf12000001/announce")); n != 2 {
			t.Errorf("announced %d times, want again after reconnecting", n)
		}
		status := onTopic(msgs, "homestat/devices/a4cf12000001/status")
		if got := string(status[len(status)-1].Payload); got != `{"state":"online"}` {
			t.Errorf("status after reconnecting = %s, want online", got)
		}
		cancel()
		<-done
	})
}
