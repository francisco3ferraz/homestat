package sim_test

import (
	"context"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"testing/synctest"
	"time"

	"homestat/simulator/sim"
)

// running is a simulated home inside a synctest bubble, driven through its control API.
type running struct {
	t      *testing.T
	broker *fakeBroker
	api    http.Handler
}

// start must be called inside a synctest bubble. The home stops when the test ends.
func start(t *testing.T, home string) *running {
	t.Helper()
	broker := &fakeBroker{}
	s := sim.New(mustLoad(t, home), broker, creds, quiet)
	ctx, cancel := context.WithCancel(t.Context())
	done := make(chan struct{})
	go func() { s.Run(ctx); close(done) }()
	t.Cleanup(func() { cancel(); <-done })
	synctest.Wait()
	return &running{t: t, broker: broker, api: s.Handler()}
}

// call returns once every Device has finished reacting to the request.
func (r *running) call(method, path, body string) *httptest.ResponseRecorder {
	r.t.Helper()
	rec := httptest.NewRecorder()
	r.api.ServeHTTP(rec, httptest.NewRequest(method, path, strings.NewReader(body)))
	synctest.Wait()
	return rec
}

func (r *running) mustCall(method, path, body string, wantStatus int) *httptest.ResponseRecorder {
	r.t.Helper()
	rec := r.call(method, path, body)
	if rec.Code != wantStatus {
		r.t.Fatalf("%s %s = %d %s, want %d", method, path, rec.Code, rec.Body, wantStatus)
	}
	return rec
}

// since returns the messages published after the first n.
func (r *running) since(n int) []published {
	return r.broker.Messages()[n:]
}

type listedDevice struct {
	ID      string `json:"id"`
	Name    string `json:"name"`
	State   string `json:"state"`
	Sensors []struct {
		Key     string `json:"key"`
		Metrics []struct {
			Key          string `json:"key"`
			Name         string `json:"name"`
			Unit         string `json:"unit"`
			Kind         string `json:"kind"`
			Value        any    `json:"value"`
			AnomalyUntil string `json:"anomalyUntil"`
		} `json:"metrics"`
	} `json:"sensors"`
}

func (r *running) devices() map[string]listedDevice {
	r.t.Helper()
	rec := r.mustCall("GET", "/devices", "", http.StatusOK)
	var list []listedDevice
	if err := json.Unmarshal(rec.Body.Bytes(), &list); err != nil {
		r.t.Fatalf("GET /devices: %v\n%s", err, rec.Body)
	}
	out := map[string]listedDevice{}
	for _, d := range list {
		out[d.ID] = d
	}
	return out
}

func TestListShowsEachDeviceWithItsStateSensorsAndLatestValues(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen+`
  - id: a4cf12000099
    name: Garage
`)
		devices := home.devices()

		k := devices["a4cf12000001"]
		if k.Name != "Kitchen" || k.State != "online" || len(k.Sensors) != 2 {
			t.Fatalf("kitchen = %+v", k)
		}
		temp := k.Sensors[0].Metrics[0]
		if temp.Key != "temperature" || temp.Unit != "°C" || temp.Kind != "numeric" {
			t.Errorf("temperature = %+v", temp)
		}
		if _, ok := temp.Value.(float64); !ok {
			t.Errorf("temperature value = %v, want the number last published", temp.Value)
		}
		if motion := k.Sensors[1].Metrics[0]; motion.Value != false || motion.Unit != "" {
			t.Errorf("motion = %+v, want false and no unit", motion)
		}
		if g := devices["a4cf12000099"]; g.State != "online" || len(g.Sensors) != 0 {
			t.Errorf("garage = %+v", g)
		}
	})
}

func TestKilledDeviceFiresItsLastWillAndFallsSilentUntilRevived(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())

		home.mustCall("POST", "/devices/a4cf12000001/kill", "", http.StatusNoContent)
		time.Sleep(5 * time.Minute)
		synctest.Wait()

		got := home.since(before)
		if len(got) != 1 || got[0].ClientID != "broker" || got[0].Topic != "homestat/devices/a4cf12000001/status" || string(got[0].Payload) != `{"state":"offline"}` {
			t.Fatalf("after kill: %v, want only the broker publishing the last-will", topics(got))
		}
		if s := home.devices()["a4cf12000001"].State; s != "killed" {
			t.Errorf("state = %s, want killed", s)
		}
		home.mustCall("POST", "/devices/a4cf12000001/kill", "", http.StatusConflict)

		before = len(home.broker.Messages())
		home.mustCall("POST", "/devices/a4cf12000001/revive", "", http.StatusAccepted)
		got = home.since(before)
		if len(got) < 3 || !strings.HasSuffix(got[0].Topic, "/announce") || string(got[1].Payload) != `{"state":"online"}` || !strings.HasSuffix(got[2].Topic, "/readings") {
			t.Fatalf("after revive: %v, want announce, online, then readings", topics(got))
		}
		if s := home.devices()["a4cf12000001"].State; s != "online" {
			t.Errorf("state = %s, want online", s)
		}
		home.mustCall("POST", "/devices/a4cf12000001/revive", "", http.StatusConflict)
		assertAllValid(t, home.broker.Messages())
	})
}

func TestDisconnectedDeviceSaysOfflineItselfThenFallsSilent(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())

		home.mustCall("POST", "/devices/a4cf12000001/disconnect", "", http.StatusNoContent)
		time.Sleep(5 * time.Minute)
		synctest.Wait()

		got := home.since(before)
		if len(got) != 1 || got[0].ClientID != "a4cf12000001" || string(got[0].Payload) != `{"state":"offline"}` || !got[0].Retained {
			t.Fatalf("after disconnect: %v, want the device's own retained offline and nothing else", topics(got))
		}
		if !home.broker.allClosed() {
			t.Errorf("connection left open")
		}
		if s := home.devices()["a4cf12000001"].State; s != "disconnected" {
			t.Errorf("state = %s, want disconnected", s)
		}
	})
}

func TestUnknownDeviceIsNotFound(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		start(t, kitchen).mustCall("POST", "/devices/a4cf12ffffff/kill", "", http.StatusNotFound)
	})
}

func topics(msgs []published) []string {
	var out []string
	for _, m := range msgs {
		out = append(out, m.Topic+" "+string(m.Payload))
	}
	return out
}

// valuesOf returns each published value of the metric, keyed by its offset from start.
func valuesOf(t *testing.T, msgs []published, deviceID, metric string, start time.Time) map[time.Duration]any {
	t.Helper()
	out := map[time.Duration]any{}
	for _, r := range readingsOf(t, msgs, deviceID) {
		if v, ok := r.Values[metric]; ok {
			out[r.At.Sub(start)] = v
		}
	}
	return out
}

func TestAnomalyHoldsAValueForItsDurationThenReturnsToBaseline(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		time.Sleep(10 * time.Second)
		before, injected := len(home.broker.Messages()), time.Now()

		home.mustCall("POST", "/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": 35, "duration": "2m"}`, http.StatusNoContent)
		if until := home.devices()["a4cf12000001"].Sensors[0].Metrics[0].AnomalyUntil; until != injected.Add(2*time.Minute).UTC().Format(time.RFC3339) {
			t.Errorf("anomalyUntil = %q, want two minutes from now", until)
		}
		time.Sleep(3 * time.Minute)
		synctest.Wait()

		got := valuesOf(t, home.since(before), "a4cf12000001", "temperature", injected)
		for _, at := range []time.Duration{0, 30 * time.Second, 60 * time.Second, 90 * time.Second} {
			if got[at] != 35.0 {
				t.Errorf("temperature %v into the anomaly = %v, want 35", at, got[at])
			}
		}
		after, ok := got[2*time.Minute].(float64)
		if !ok || after < 15 || after > 27 {
			t.Errorf("temperature when the anomaly ends = %v, want an immediate reading back near the 21 °C baseline", got[2*time.Minute])
		}
		if until := home.devices()["a4cf12000001"].Sensors[0].Metrics[0].AnomalyUntil; until != "" {
			t.Errorf("anomalyUntil = %q after it ended", until)
		}
		assertAllValid(t, home.broker.Messages())
	})
}

func TestAnomalyCurveIsInterpolatedAcrossItsDuration(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before, injected := len(home.broker.Messages()), time.Now()

		home.mustCall("POST", "/devices/a4cf12000001/metrics/humidity/anomaly", `{"curve": [50, 90, 70], "duration": "2m"}`, http.StatusNoContent)
		time.Sleep(2 * time.Minute)
		synctest.Wait()

		got := valuesOf(t, home.since(before), "a4cf12000001", "humidity", injected)
		want := map[time.Duration]float64{0: 50, 30 * time.Second: 70, 60 * time.Second: 90, 90 * time.Second: 80}
		for at, v := range want {
			if got[at] != v {
				t.Errorf("humidity %v into the curve = %v, want %v", at, got[at], v)
			}
		}
	})
}

func TestBooleanAnomalyPublishesTheChangeAndTheReturnAtOnce(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, `
devices:
  - id: a4cf12000005
    name: Boiler room
    sensors:
      - key: mq2
        metrics:
          - profile: gas
`)
		time.Sleep(10 * time.Second)
		before, injected := len(home.broker.Messages()), time.Now()

		home.mustCall("POST", "/devices/a4cf12000005/metrics/gas/anomaly", `{"value": true, "duration": "15s"}`, http.StatusNoContent)
		time.Sleep(time.Minute)
		synctest.Wait()

		got := valuesOf(t, home.since(before), "a4cf12000005", "gas", injected)
		want := map[time.Duration]any{0: true, 15 * time.Second: false}
		if len(got) != len(want) {
			t.Errorf("gas published %v, want %v (each change, at once)", got, want)
		}
		for at, v := range want {
			if got[at] != v {
				t.Errorf("gas %v after injecting = %v, want %v", at, got[at], v)
			}
		}
		assertAllValid(t, home.broker.Messages())
	})
}

func TestInvalidAnomaliesAreRejected(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		cases := []struct {
			path, body string
			status     int
		}{
			{"/devices/a4cf12000001/metrics/pressure/anomaly", `{"value": 1, "duration": "1m"}`, http.StatusNotFound},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": 35}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": 35, "duration": "-1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"duration": "1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": null, "duration": "1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": 35, "curve": [1, 2], "duration": "1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": true, "duration": "1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"curve": [1], "duration": "1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/temperature/anomaly", `{"value": 35, "duration": "1m", "colour": "red"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/motion/anomaly", `{"value": 1, "duration": "1m"}`, http.StatusBadRequest},
			{"/devices/a4cf12000001/metrics/motion/anomaly", `{"curve": [0, 1], "duration": "1m"}`, http.StatusBadRequest},
		}
		for _, c := range cases {
			home.mustCall("POST", c.path, c.body, c.status)
		}
	})
}
