package sim_test

import (
	"context"
	"encoding/json"
	"maps"
	"net/http"
	"net/http/httptest"
	"slices"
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

func TestDisconnectedDeviceSaysOfflineItselfAndFallsSilentUntilRevived(t *testing.T) {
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

		before = len(home.broker.Messages())
		home.mustCall("POST", "/devices/a4cf12000001/revive", "", http.StatusAccepted)
		got = home.since(before)
		if len(got) < 2 || !strings.HasSuffix(got[0].Topic, "/announce") || string(got[1].Payload) != `{"state":"online"}` {
			t.Fatalf("after revive: %v, want announce then online", topics(got))
		}
		assertAllValid(t, home.broker.Messages())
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
		assertAllValid(t, home.broker.Messages())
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

type announcement struct {
	Sensors []struct {
		Key     string
		Metrics []struct{ Key, Unit, Kind string }
	}
}

func announcesOf(t *testing.T, msgs []published, deviceID string) []announcement {
	t.Helper()
	var out []announcement
	for _, m := range onTopic(msgs, "homestat/devices/"+deviceID+"/announce") {
		var a announcement
		if err := json.Unmarshal(m.Payload, &a); err != nil {
			t.Fatal(err)
		}
		out = append(out, a)
	}
	return out
}

func (a announcement) sensorKeys() []string {
	var keys []string
	for _, s := range a.Sensors {
		keys = append(keys, s.Key)
	}
	return keys
}

func TestAddedSensorIsAnnouncedAndReportsAtOnce(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		time.Sleep(10 * time.Second)
		before := len(home.broker.Messages())

		home.mustCall("POST", "/devices/a4cf12000001/sensors", `{"key": "mq2", "metrics": [{"profile": "gas", "name": "Smoke"}]}`, http.StatusCreated)

		got := home.since(before)
		announces := announcesOf(t, got, "a4cf12000001")
		if len(announces) != 1 || !slices.Equal(announces[0].sensorKeys(), []string{"dht11", "pir", "mq2"}) {
			t.Fatalf("announces = %+v, want one listing dht11, pir and mq2", announces)
		}
		readings := readingsOf(t, got, "a4cf12000001")
		if len(readings) != 1 || readings[0].Values["gas"] != false {
			t.Errorf("readings = %+v, want gas reported straight after the announce", readings)
		}
		if !retainedQoS1(got[0]) {
			t.Errorf("re-announce = %+v, want retained at QoS 1", got[0])
		}
		if s := home.devices()["a4cf12000001"].Sensors; len(s) != 3 || s[2].Metrics[0].Name != "Smoke" {
			t.Errorf("listed sensors = %+v", s)
		}
		assertAllValid(t, home.broker.Messages())
	})
}

func TestRemovedSensorIsAnnouncedAwayAndStopsReporting(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())

		home.mustCall("DELETE", "/devices/a4cf12000001/sensors/pir", "", http.StatusNoContent)
		time.Sleep(10 * time.Minute)
		synctest.Wait()

		got := home.since(before)
		announces := announcesOf(t, got, "a4cf12000001")
		if len(announces) != 1 || !slices.Equal(announces[0].sensorKeys(), []string{"dht11"}) {
			t.Fatalf("announces = %+v, want one listing only dht11", announces)
		}
		for _, r := range readingsOf(t, got, "a4cf12000001") {
			if _, ok := r.Values["motion"]; ok {
				t.Fatalf("motion still reported after its sensor was removed: %+v", r.Values)
			}
		}
		home.mustCall("DELETE", "/devices/a4cf12000001/sensors/pir", "", http.StatusNotFound)
		assertAllValid(t, home.broker.Messages())
	})
}

func TestSensorChangedWhileKilledIsAnnouncedOnRevival(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		home.mustCall("POST", "/devices/a4cf12000001/kill", "", http.StatusNoContent)
		before := len(home.broker.Messages())

		home.mustCall("DELETE", "/devices/a4cf12000001/sensors/dht11", "", http.StatusNoContent)
		if n := len(home.since(before)); n != 0 {
			t.Fatalf("a killed device published %d messages", n)
		}
		home.mustCall("POST", "/devices/a4cf12000001/revive", "", http.StatusAccepted)

		announces := announcesOf(t, home.since(before), "a4cf12000001")
		if len(announces) != 1 || !slices.Equal(announces[0].sensorKeys(), []string{"pir"}) {
			t.Errorf("announces = %+v, want one listing only pir", announces)
		}
		assertAllValid(t, home.broker.Messages())
	})
}

func TestInvalidSensorsAreRejected(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())
		for _, body := range []string{
			`{"key": "pir", "metrics": [{"profile": "gas"}]}`,
			`{"key": "dht22", "metrics": [{"profile": "temperature"}]}`,
			`{"key": "bmp", "metrics": [{"profile": "pressure"}]}`,
			`{"key": "mq2", "metrics": []}`,
			`{"key": "mq2", "metrics": [{"profile": "gas", "colour": "red"}]}`,
			`not json`,
		} {
			home.mustCall("POST", "/devices/a4cf12000001/sensors", body, http.StatusBadRequest)
		}
		if n := len(home.since(before)); n != 0 {
			t.Errorf("rejected sensors published %d messages", n)
		}
	})
}

func retainedQoS1(m published) bool { return m.Retained && m.QoS == 1 }

func TestDeviceCanAnnounceAConflictingUnit(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())

		home.mustCall("PATCH", "/devices/a4cf12000001/metrics/temperature", `{"unit": "°F"}`, http.StatusNoContent)
		time.Sleep(time.Minute)
		synctest.Wait()

		got := home.since(before)
		announces := announcesOf(t, got, "a4cf12000001")
		if len(announces) != 1 {
			t.Fatalf("announced %d times, want once", len(announces))
		}
		if temp := announces[0].Sensors[0].Metrics[0]; temp.Key != "temperature" || temp.Unit != "°F" || temp.Kind != "numeric" {
			t.Errorf("announced temperature = %+v, want numeric in °F", temp)
		}
		readings := readingsOf(t, got, "a4cf12000001")
		if len(readings) == 0 {
			t.Fatal("no readings after the change")
		}
		for _, r := range readings {
			if _, ok := r.Values["temperature"].(float64); !ok {
				t.Errorf("temperature = %v, want a number", r.Values["temperature"])
			}
		}
		assertAllValid(t, home.broker.Messages())
	})
}

func TestDeviceCanAnnounceAConflictingKind(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())

		home.mustCall("PATCH", "/devices/a4cf12000001/metrics/humidity", `{"kind": "boolean"}`, http.StatusNoContent)
		home.mustCall("PATCH", "/devices/a4cf12000001/metrics/motion", `{"kind": "numeric", "unit": "lux"}`, http.StatusNoContent)

		got := home.since(before)
		last := announcesOf(t, got, "a4cf12000001")[1]
		if h := last.Sensors[0].Metrics[1]; h.Kind != "boolean" || h.Unit != "" {
			t.Errorf("announced humidity = %+v, want boolean without a unit", h)
		}
		if m := last.Sensors[1].Metrics[0]; m.Kind != "numeric" || m.Unit != "lux" {
			t.Errorf("announced motion = %+v, want numeric in lux", m)
		}
		values := map[string]any{}
		for _, r := range readingsOf(t, got, "a4cf12000001") {
			maps.Copy(values, r.Values)
		}
		if _, ok := values["humidity"].(bool); !ok {
			t.Errorf("humidity = %v, want a boolean", values["humidity"])
		}
		if _, ok := values["motion"].(float64); !ok {
			t.Errorf("motion = %v, want a number", values["motion"])
		}
		assertAllValid(t, home.broker.Messages())
	})
}

func TestInvalidMetricChangesAreRejected(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before := len(home.broker.Messages())
		cases := []struct {
			key, body string
			status    int
		}{
			{"pressure", `{"unit": "hPa"}`, http.StatusNotFound},
			{"temperature", `{}`, http.StatusBadRequest},
			{"temperature", `{"unit": ""}`, http.StatusBadRequest},
			{"temperature", `{"kind": "text"}`, http.StatusBadRequest},
			{"motion", `{"unit": "lux"}`, http.StatusBadRequest},
			{"motion", `{"kind": "numeric"}`, http.StatusBadRequest},
		}
		for _, c := range cases {
			home.mustCall("PATCH", "/devices/a4cf12000001/metrics/"+c.key, c.body, c.status)
		}
		if n := len(home.since(before)); n != 0 {
			t.Errorf("rejected changes published %d messages", n)
		}
	})
}

func TestAnomalyCurvePublishesEachOfItsPoints(t *testing.T) {
	synctest.Test(t, func(t *testing.T) {
		home := start(t, kitchen)
		before, injected := len(home.broker.Messages()), time.Now()

		home.mustCall("POST", "/devices/a4cf12000001/metrics/temperature/anomaly", `{"curve": [21, 35, 21], "duration": "40s"}`, http.StatusNoContent)
		time.Sleep(time.Minute)
		synctest.Wait()

		if peak := valuesOf(t, home.since(before), "a4cf12000001", "temperature", injected)[20*time.Second]; peak != 35.0 {
			t.Errorf("temperature at the curve's peak, 20s in = %v, want 35 even though it falls between the 30s readings", peak)
		}
		assertAllValid(t, home.broker.Messages())
	})
}
