package sim

import (
	"hash/fnv"
	"math"
	"math/rand/v2"
	"time"
)

// Seeding from the Device and Metric makes a home produce the same values on every run.
func newRand(deviceID, metricKey string) *rand.Rand {
	h := fnv.New64a()
	h.Write([]byte(deviceID + "/" + metricKey))
	return rand.New(rand.NewPCG(h.Sum64(), 0))
}

type numericSignal struct {
	spec MetricSpec
	rng  *rand.Rand
}

func (s *numericSignal) at(t time.Time) float64 {
	v := s.spec.Baseline
	if s.spec.Pattern.Type == Daily {
		hour := float64(t.UTC().Hour()) + float64(t.UTC().Minute())/60 + float64(t.UTC().Second())/3600
		v += s.spec.Pattern.Amplitude * math.Cos(2*math.Pi*(hour-s.spec.Pattern.PeakHour)/24)
	}
	v += s.rng.NormFloat64() * s.spec.Noise
	if s.spec.Min != nil {
		v = max(v, *s.spec.Min)
	}
	if s.spec.Max != nil {
		v = min(v, *s.spec.Max)
	}
	return round2(v)
}

func round2(v float64) float64 { return math.Round(v*100) / 100 }

// A random pattern is a Poisson process: the gaps between departures from the
// baseline are exponentially distributed, averaging an hour / Rate.
type booleanSignal struct {
	spec       MetricSpec
	rng        *rand.Rand
	value      bool
	nextChange time.Time // zero when the value never changes
}

func newBooleanSignal(spec MetricSpec, rng *rand.Rand, now time.Time) *booleanSignal {
	s := &booleanSignal{spec: spec, rng: rng, value: spec.Baseline != 0}
	if spec.Pattern.Type == Random {
		s.nextChange = now.Add(s.quietGap())
	}
	return s
}

// advance reports whether the value is different from before.
func (s *booleanSignal) advance(now time.Time) bool {
	before := s.value
	for !s.nextChange.IsZero() && !now.Before(s.nextChange) {
		s.value = !s.value
		if s.value != (s.spec.Baseline != 0) {
			s.nextChange = s.nextChange.Add(s.spec.Pattern.Hold)
		} else {
			s.nextChange = s.nextChange.Add(s.quietGap())
		}
	}
	return s.value != before
}

func (s *booleanSignal) quietGap() time.Duration {
	mean := float64(time.Hour) / s.spec.Pattern.Rate
	return max(time.Second, time.Duration(s.rng.ExpFloat64()*mean).Truncate(time.Second))
}
