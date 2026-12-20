package sim

import (
	"bytes"
	"errors"
	"fmt"
	"time"

	"gopkg.in/yaml.v3"

	"github.com/francisco3ferraz/homestat/contract"
)

type MetricKind string

const (
	Numeric MetricKind = "numeric"
	Boolean MetricKind = "boolean"
)

type Home struct {
	Devices []DeviceSpec
}

type DeviceSpec struct {
	ID       string
	Name     string
	Firmware string // the Firmware Release version it announces; empty to announce none
	Sensors  []SensorSpec
}

type SensorSpec struct {
	Key     string
	Metrics []MetricSpec
}

type MetricSpec struct {
	Key      string
	Name     string
	Unit     string
	Kind     MetricKind
	Interval time.Duration // for a boolean, the heartbeat between unchanged values
	Baseline float64       // for a boolean, 0 is false and 1 is true
	Noise    float64       // standard deviation
	Min, Max *float64      // nil means unbounded
	Pattern  Pattern
}

type PatternType string

const (
	Steady PatternType = "steady"
	Daily  PatternType = "daily"  // a 24 h cosine curve around the baseline, numeric only
	Random PatternType = "random" // leaves the baseline at random moments, boolean only
)

type Pattern struct {
	Type PatternType `yaml:"type"`
	// Daily: swings baseline ± Amplitude, peaking at PeakHour UTC.
	Amplitude float64 `yaml:"amplitude"`
	PeakHour  float64 `yaml:"peakHour"`
	// Random: leaves the baseline Rate times an hour on average, for Hold each time.
	Rate float64       `yaml:"rate"`
	Hold time.Duration `yaml:"hold"`
}

// Pointer fields are nil when the home file leaves them out, so the profile's value is kept.
type yamlHome struct {
	Devices []struct {
		ID       string       `yaml:"id"`
		Name     string       `yaml:"name"`
		Firmware string       `yaml:"firmware"`
		Sensors  []yamlSensor `yaml:"sensors"`
	} `yaml:"devices"`
}

type yamlSensor struct {
	Key     string       `yaml:"key"`
	Metrics []yamlMetric `yaml:"metrics"`
}

type yamlMetric struct {
	Profile  string         `yaml:"profile"`
	Key      *string        `yaml:"key"`
	Name     *string        `yaml:"name"`
	Unit     *string        `yaml:"unit"`
	Kind     *MetricKind    `yaml:"kind"`
	Interval *time.Duration `yaml:"interval"`
	Baseline *scalar        `yaml:"baseline"`
	Noise    *float64       `yaml:"noise"`
	Min      *float64       `yaml:"min"`
	Max      *float64       `yaml:"max"`
	Pattern  *Pattern       `yaml:"pattern"`
}

// scalar lets a baseline be written as a number or as true/false.
type scalar float64

func (s *scalar) UnmarshalYAML(n *yaml.Node) error {
	var b bool
	if err := n.Decode(&b); err == nil {
		*s = 0
		if b {
			*s = 1
		}
		return nil
	}
	var f float64
	if err := n.Decode(&f); err != nil {
		return fmt.Errorf("line %d: baseline must be a number or true/false", n.Line)
	}
	*s = scalar(f)
	return nil
}

func LoadHome(data []byte) (Home, error) {
	var raw yamlHome
	dec := yaml.NewDecoder(bytes.NewReader(data))
	dec.KnownFields(true)
	if err := dec.Decode(&raw); err != nil {
		return Home{}, fmt.Errorf("home: %w", err)
	}
	if len(raw.Devices) == 0 {
		return Home{}, errors.New("home: no devices defined")
	}
	var home Home
	ids := map[string]bool{}
	for i, rd := range raw.Devices {
		d := DeviceSpec{ID: rd.ID, Name: rd.Name, Firmware: rd.Firmware}
		if d.Name == "" {
			return Home{}, fmt.Errorf("home: device %d: name is required", i+1)
		}
		if d.ID == "" {
			return Home{}, fmt.Errorf("home: device %q: id is required (its MAC address, 12 lowercase hex digits)", d.Name)
		}
		if !contract.DeviceIDPattern.MatchString(d.ID) {
			return Home{}, fmt.Errorf("home: device %q: id %q must be 12 lowercase hex digits", d.Name, d.ID)
		}
		if ids[d.ID] {
			return Home{}, fmt.Errorf("home: device %q: duplicate id %s", d.Name, d.ID)
		}
		ids[d.ID] = true
		for _, rs := range rd.Sensors {
			s, err := resolveSensor(rs)
			if err != nil {
				return Home{}, fmt.Errorf("home: device %q, %w", d.Name, err)
			}
			d.Sensors = append(d.Sensors, s)
		}
		if err := d.check(); err != nil {
			return Home{}, fmt.Errorf("home: device %q: %w", d.Name, err)
		}
		home.Devices = append(home.Devices, d)
	}
	return home, nil
}

func (d DeviceSpec) check() error {
	sensors, metrics := map[string]bool{}, map[string]bool{}
	for _, s := range d.Sensors {
		if sensors[s.Key] {
			return fmt.Errorf("duplicate sensor key %q", s.Key)
		}
		sensors[s.Key] = true
		for _, m := range s.Metrics {
			if metrics[m.Key] {
				return fmt.Errorf("metric %q is reported twice; a metric key may appear once per device", m.Key)
			}
			metrics[m.Key] = true
		}
	}
	if err := contract.Validate(contract.Announce, d.announce()); err != nil {
		return fmt.Errorf("would not announce a valid message: %w", err)
	}
	return nil
}

func resolveSensor(rs yamlSensor) (SensorSpec, error) {
	s := SensorSpec{Key: rs.Key}
	for _, rm := range rs.Metrics {
		m, err := resolveMetric(rm)
		if err != nil {
			return s, fmt.Errorf("sensor %q: %w", s.Key, err)
		}
		s.Metrics = append(s.Metrics, m)
	}
	return s, nil
}

func resolveMetric(rm yamlMetric) (MetricSpec, error) {
	var m MetricSpec
	if rm.Profile != "" {
		p, ok := Profiles[rm.Profile]
		if !ok {
			return m, fmt.Errorf("unknown profile %q", rm.Profile)
		}
		m = p
	}
	set(&m.Key, rm.Key)
	set(&m.Name, rm.Name)
	set(&m.Unit, rm.Unit)
	set(&m.Kind, rm.Kind)
	set(&m.Interval, rm.Interval)
	set(&m.Noise, rm.Noise)
	set(&m.Pattern, rm.Pattern)
	if rm.Baseline != nil {
		m.Baseline = float64(*rm.Baseline)
	}
	if rm.Min != nil {
		m.Min = rm.Min
	}
	if rm.Max != nil {
		m.Max = rm.Max
	}
	if m.Key == "" {
		return m, errors.New("metric needs a profile or a key")
	}
	if m.Interval == 0 {
		m.Interval = map[MetricKind]time.Duration{Numeric: 30 * time.Second, Boolean: 60 * time.Second}[m.Kind]
	}
	if m.Interval < time.Second || m.Interval%time.Second != 0 {
		return m, fmt.Errorf("metric %q: interval must be a whole number of seconds", m.Key)
	}
	if m.Pattern.Type == "" {
		m.Pattern.Type = Steady
	}
	switch {
	case m.Pattern.Type == Steady:
	case m.Pattern.Type == Daily && m.Kind == Numeric:
	case m.Pattern.Type == Random && m.Kind == Boolean:
		if m.Pattern.Rate <= 0 || m.Pattern.Hold <= 0 {
			return m, fmt.Errorf("metric %q: random pattern needs a positive rate and hold", m.Key)
		}
	default:
		return m, fmt.Errorf("metric %q: pattern %q does not apply to a %s metric", m.Key, m.Pattern.Type, m.Kind)
	}
	return m, nil
}

func set[T any](dst *T, src *T) {
	if src != nil {
		*dst = *src
	}
}
