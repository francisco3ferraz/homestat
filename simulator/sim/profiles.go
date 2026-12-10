package sim

import "time"

func ptr(f float64) *float64 { return &f }

// Any field a home file sets next to `profile:` overrides the profile.
var Profiles = map[string]MetricSpec{
	"temperature": {
		Key: "temperature", Name: "Temperature", Unit: "°C", Kind: Numeric,
		Baseline: 21, Noise: 0.2,
		Pattern: Pattern{Type: Daily, Amplitude: 2, PeakHour: 15},
	},
	"humidity": {
		Key: "humidity", Name: "Humidity", Unit: "%", Kind: Numeric,
		Baseline: 50, Noise: 1, Min: ptr(0), Max: ptr(100),
		Pattern: Pattern{Type: Daily, Amplitude: 5, PeakHour: 5},
	},
	"motion": {
		Key: "motion", Name: "Motion", Kind: Boolean,
		Pattern: Pattern{Type: Random, Rate: 6, Hold: 30 * time.Second},
	},
	"gas": {
		Key: "gas", Name: "Gas detected", Kind: Boolean,
		Pattern: Pattern{Type: Steady},
	},
	"wetness": {
		Key: "wetness", Name: "Wetness", Unit: "%", Kind: Numeric,
		Baseline: 0, Noise: 0.5, Min: ptr(0), Max: ptr(100),
		Pattern: Pattern{Type: Steady},
	},
}
