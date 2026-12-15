package sim_test

import (
	"strings"
	"testing"

	"github.com/francisco3ferraz/homestat/simulator/sim"
)

func TestMetricFieldsOverrideTheProfile(t *testing.T) {
	home := mustLoad(t, `
devices:
  - id: a4cf12000010
    name: Greenhouse
    sensors:
      - key: ds18b20
        metrics:
          - profile: temperature
            key: soil_temperature
            name: Soil temperature
            baseline: 15
            interval: 10s
`)
	m := home.Devices[0].Sensors[0].Metrics[0]
	if m.Key != "soil_temperature" || m.Name != "Soil temperature" || m.Baseline != 15 || m.Interval.Seconds() != 10 {
		t.Errorf("metric = %+v, want overrides applied", m)
	}
	if m.Unit != "°C" || m.Kind != sim.Numeric {
		t.Errorf("metric = %+v, want unit and kind kept from the temperature profile", m)
	}
}

func TestDefaultProfilesShip(t *testing.T) {
	for _, name := range []string{"temperature", "humidity", "motion", "gas", "wetness"} {
		mustLoad(t, `
devices:
  - id: a4cf12000011
    name: Test device
    sensors: [{key: s, metrics: [{profile: `+name+`}]}]
`)
	}
}

func TestInvalidHomesAreRejected(t *testing.T) {
	device := func(body string) string {
		return "devices:\n  - id: a4cf12000020\n    name: Test device\n    sensors:\n" + body
	}
	cases := map[string]struct{ yaml, wantErr string }{
		"no devices":          {"devices: []", "no devices"},
		"unknown field":       {"devices:\n  - id: a4cf12000020\n    name: Test device\n    colour: red\n", "colour"},
		"missing id":          {"devices:\n  - name: Test device\n    sensors: []\n", "id is required"},
		"missing name":        {"devices:\n  - id: a4cf12000020\n    sensors: []\n", "name is required"},
		"uppercase id":        {"devices:\n  - id: A4CF12000020\n    name: Test device\n    sensors: []\n", "lowercase hex"},
		"duplicate ids":       {"devices:\n  - {id: a4cf12000020, name: A}\n  - {id: a4cf12000020, name: B}\n", "duplicate id"},
		"unknown profile":     {device("      - {key: s, metrics: [{profile: pressure}]}\n"), "unknown profile"},
		"metric twice":        {device("      - {key: a, metrics: [{profile: temperature}]}\n      - {key: b, metrics: [{profile: temperature}]}\n"), "once per device"},
		"duplicate sensor":    {device("      - {key: a, metrics: [{profile: temperature}]}\n      - {key: a, metrics: [{profile: humidity}]}\n"), "duplicate sensor"},
		"boolean with unit":   {device("      - {key: s, metrics: [{profile: motion, unit: lux}]}\n"), "valid message"},
		"bad metric key":      {device("      - {key: s, metrics: [{profile: temperature, key: Temp}]}\n"), "valid message"},
		"sub-second interval": {device("      - {key: s, metrics: [{profile: temperature, interval: 1500ms}]}\n"), "whole number of seconds"},
		"daily boolean":       {device("      - {key: s, metrics: [{profile: gas, pattern: {type: daily}}]}\n"), "does not apply"},
		"random without rate": {device("      - {key: s, metrics: [{profile: motion, pattern: {type: random}}]}\n"), "positive rate"},
		"text baseline":       {device("      - {key: s, metrics: [{profile: temperature, baseline: warm}]}\n"), "baseline"},
		"long firmware":       {"devices:\n  - {id: a4cf12000020, name: A, firmware: v0.3.0-2-g1a2b3c4-and-far-too-long}\n", "valid message"},
	}
	for name, c := range cases {
		t.Run(name, func(t *testing.T) {
			_, err := sim.LoadHome([]byte(c.yaml))
			if err == nil {
				t.Fatalf("loaded without error")
			}
			if !strings.Contains(err.Error(), c.wantErr) {
				t.Errorf("error %q does not mention %q", err, c.wantErr)
			}
		})
	}
}

func mustLoad(t *testing.T, yaml string) sim.Home {
	t.Helper()
	home, err := sim.LoadHome([]byte(yaml))
	if err != nil {
		t.Fatalf("LoadHome: %v", err)
	}
	return home
}
