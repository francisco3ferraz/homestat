package sim

import (
	"slices"
	"time"
)

type readingsLoop struct {
	deviceID string
	metrics  []*metricState
}

// Exactly one of numeric and boolean is set.
type metricState struct {
	spec    MetricSpec
	numeric *numericSignal
	boolean *booleanSignal
	nextDue time.Time // the next periodic publish, which for a boolean is its heartbeat
	last    any       // the value last published, nil before the first
	anomaly *anomaly
}

type anomaly struct {
	start, end time.Time
	// One value is held. More are spread evenly from start to end and joined by straight lines.
	curve []float64
	// The curve's next point between start and end, zero once there are none left. Reaching it
	// publishes a Reading, so a peak between two interval ticks isn't missed.
	nextPoint time.Time
}

func (a *anomaly) pointAfter(t time.Time) time.Time {
	if len(a.curve) < 3 {
		return time.Time{}
	}
	step := a.end.Sub(a.start) / time.Duration(len(a.curve)-1)
	for p := a.start.Add(step); p.Before(a.end); p = p.Add(step) {
		if p.After(t) {
			return p
		}
	}
	return time.Time{}
}

func (a anomaly) at(t time.Time) float64 {
	if len(a.curve) == 1 {
		return a.curve[0]
	}
	pos := float64(t.Sub(a.start)) / float64(a.end.Sub(a.start)) * float64(len(a.curve)-1)
	i := min(int(pos), len(a.curve)-2)
	return round2(a.curve[i] + (pos-float64(i))*(a.curve[i+1]-a.curve[i]))
}

func newReadingsLoop(d DeviceSpec, now time.Time) *readingsLoop {
	l := &readingsLoop{deviceID: d.ID}
	for _, s := range d.Sensors {
		for _, m := range s.Metrics {
			l.add(m, now)
		}
	}
	return l
}

func (l *readingsLoop) add(m MetricSpec, now time.Time) {
	st := &metricState{spec: m, nextDue: now}
	rng := newRand(l.deviceID, m.Key)
	if m.Kind == Boolean {
		st.boolean = newBooleanSignal(m, rng, now)
	} else {
		st.numeric = &numericSignal{spec: m, rng: rng}
	}
	l.metrics = append(l.metrics, st)
}

func (l *readingsLoop) remove(key string) {
	l.metrics = slices.DeleteFunc(l.metrics, func(m *metricState) bool { return m.spec.Key == key })
}

func (l *readingsLoop) publishAllAt(now time.Time) {
	for _, m := range l.metrics {
		m.nextDue = now
	}
}

func (l *readingsLoop) due(now time.Time) map[string]any {
	values := map[string]any{}
	for _, m := range l.metrics {
		if v, ok := m.due(now); ok {
			values[m.spec.Key] = v
			m.last = v
			m.nextDue = now.Add(m.spec.Interval)
		}
	}
	return values
}

// A boolean is due whenever its value differs from the last one published. A
// numeric Metric is also due the moment an anomaly ends, so the return to the
// baseline shows at once.
func (m *metricState) due(now time.Time) (any, bool) {
	ended := m.anomaly != nil && !now.Before(m.anomaly.end)
	if ended {
		m.anomaly = nil
	}
	if m.boolean != nil {
		m.boolean.advance(now)
		v := m.boolean.value
		if m.anomaly != nil {
			v = m.anomaly.curve[0] != 0
		}
		return v, v != m.last || !now.Before(m.nextDue)
	}
	atPoint := m.anomaly != nil && !m.anomaly.nextPoint.IsZero() && !now.Before(m.anomaly.nextPoint)
	if !ended && !atPoint && now.Before(m.nextDue) {
		return nil, false
	}
	if m.anomaly != nil {
		m.anomaly.nextPoint = m.anomaly.pointAfter(now)
		return m.anomaly.at(now), true
	}
	return m.numeric.at(now), true
}

func (m *metricState) inject(a anomaly) {
	a.nextPoint = a.pointAfter(a.start)
	m.anomaly = &a
	m.nextDue = a.start
}

// next is zero when nothing is ever due, which is the case for a Device without Sensors.
func (l *readingsLoop) next() time.Time {
	var next time.Time
	earliest := func(t time.Time) {
		if !t.IsZero() && (next.IsZero() || t.Before(next)) {
			next = t
		}
	}
	for _, m := range l.metrics {
		earliest(m.nextDue)
		if m.boolean != nil {
			earliest(m.boolean.nextChange)
		}
		if m.anomaly != nil {
			earliest(m.anomaly.end)
			earliest(m.anomaly.nextPoint)
		}
	}
	return next
}

func (l *readingsLoop) metric(key string) *metricState {
	for _, m := range l.metrics {
		if m.spec.Key == key {
			return m
		}
	}
	return nil
}
