package sim

import (
	"context"
	"encoding/json"
	"log/slog"
	"sync"
	"time"

	"homestat/contract"
)

// Run blocks until ctx is done, then disconnects every Device cleanly.
// A Device that can't reach the broker keeps retrying.
func Run(ctx context.Context, home Home, dialer Dialer, creds Credentials, log *slog.Logger) {
	var wg sync.WaitGroup
	for _, spec := range home.Devices {
		wg.Go(func() { runDevice(ctx, spec, dialer, creds, log.With("device", spec.ID)) })
	}
	wg.Wait()
}

var (
	onlinePayload  = []byte(`{"state":"online"}`)
	offlinePayload = []byte(`{"state":"offline"}`)
)

func statusMessage(deviceID string, payload []byte) Message {
	return Message{Topic: contract.Topic(deviceID, contract.Status), Payload: payload, Retained: true, QoS: 1}
}

const (
	firstRetry = time.Second
	maxRetry   = 30 * time.Second
)

func runDevice(ctx context.Context, spec DeviceSpec, dialer Dialer, creds Credentials, log *slog.Logger) {
	opts := DialOptions{
		ClientID:    spec.ID,
		Credentials: creds,
		Will:        statusMessage(spec.ID, offlinePayload),
	}
	readings := newReadingsLoop(spec, time.Now())
	for {
		conn := connect(ctx, log, dialer, opts)
		if conn == nil {
			return
		}
		if lost := session(ctx, log, spec, conn, readings); !lost {
			return
		}
		log.Warn("connection lost, reconnecting")
	}
}

// connect returns nil once ctx is done.
func connect(ctx context.Context, log *slog.Logger, dialer Dialer, opts DialOptions) Conn {
	wait := firstRetry
	for {
		conn, err := dialer.Dial(ctx, opts)
		if err == nil {
			return conn
		}
		log.Warn("connect failed", "err", err, "retry_in", wait)
		select {
		case <-ctx.Done():
			return nil
		case <-time.After(wait):
		}
		wait = min(2*wait, maxRetry)
	}
}

// session returns true if the connection was lost, false once ctx is done.
func session(ctx context.Context, log *slog.Logger, spec DeviceSpec, conn Conn, readings *readingsLoop) bool {
	publish(conn, log, Message{Topic: contract.Topic(spec.ID, contract.Announce), Payload: spec.announce(), Retained: true, QoS: 1})
	publish(conn, log, statusMessage(spec.ID, onlinePayload))
	log.Info("online", "name", spec.Name)

	readings.publishAllAt(time.Now())
	for {
		now := time.Now()
		if values := readings.due(now); len(values) > 0 {
			publish(conn, log, Message{Topic: contract.Topic(spec.ID, contract.Readings), Payload: readingsPayload(now, values)})
		}
		timer := time.NewTimer(time.Until(readings.next()))
		select {
		case <-ctx.Done():
			timer.Stop()
			// The broker only publishes the last-will when a connection drops,
			// so on a clean disconnect the Device has to say it's offline itself.
			publish(conn, log, statusMessage(spec.ID, offlinePayload))
			if err := conn.Close(); err != nil {
				log.Warn("disconnect failed", "err", err)
			}
			log.Info("offline")
			return false
		case <-conn.Lost():
			timer.Stop()
			return true
		case <-timer.C:
		}
	}
}

func publish(conn Conn, log *slog.Logger, m Message) {
	if err := conn.Publish(m); err != nil {
		log.Warn("publish failed", "topic", m.Topic, "err", err)
	}
}

func readingsPayload(t time.Time, values map[string]any) []byte {
	data, _ := json.Marshal(struct {
		TS     int64          `json:"ts"`
		Values map[string]any `json:"values"`
	}{t.UnixMilli(), values}) // only numbers and bools, so this can't fail
	return data
}

type readingsLoop struct {
	metrics []*metricState
}

// Exactly one of numeric and boolean is set.
type metricState struct {
	spec    MetricSpec
	numeric *numericSignal
	boolean *booleanSignal
	nextDue time.Time // the next periodic publish, which for a boolean is its heartbeat
}

func newReadingsLoop(d DeviceSpec, now time.Time) *readingsLoop {
	l := &readingsLoop{}
	for _, s := range d.Sensors {
		for _, m := range s.Metrics {
			st := &metricState{spec: m, nextDue: now}
			rng := newRand(d.ID, m.Key)
			if m.Kind == Boolean {
				st.boolean = newBooleanSignal(m, rng, now)
			} else {
				st.numeric = &numericSignal{spec: m, rng: rng}
			}
			l.metrics = append(l.metrics, st)
		}
	}
	return l
}

func (l *readingsLoop) publishAllAt(now time.Time) {
	for _, m := range l.metrics {
		m.nextDue = now
	}
}

func (l *readingsLoop) due(now time.Time) map[string]any {
	values := map[string]any{}
	for _, m := range l.metrics {
		changed := m.boolean != nil && m.boolean.advance(now)
		if !changed && now.Before(m.nextDue) {
			continue
		}
		if m.boolean != nil {
			values[m.spec.Key] = m.boolean.value
		} else {
			values[m.spec.Key] = m.numeric.at(now)
		}
		m.nextDue = now.Add(m.spec.Interval)
	}
	return values
}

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
	}
	return next
}
