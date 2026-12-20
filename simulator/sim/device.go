package sim

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"log/slog"
	"net/http"
	"sync"
	"time"

	"github.com/francisco3ferraz/homestat/contract"
)

type Simulator struct {
	devices []*device
	byID    map[string]*device
	dialer  Dialer
	creds   Credentials
}

func New(home Home, dialer Dialer, creds Credentials, downloads *http.Client, log *slog.Logger) *Simulator {
	s := &Simulator{byID: map[string]*device{}, dialer: dialer, creds: creds}
	for _, spec := range home.Devices {
		d := &device{
			spec:      spec,
			log:       log.With("device", spec.ID),
			downloads: downloads,
			cmds:      make(chan func()),
			stopped:   make(chan struct{}),
		}
		s.devices = append(s.devices, d)
		s.byID[spec.ID] = d
	}
	return s
}

// Run blocks until ctx is done, then disconnects every Device cleanly.
// A Device that can't reach the broker keeps retrying.
func (s *Simulator) Run(ctx context.Context) {
	var wg sync.WaitGroup
	for _, d := range s.devices {
		wg.Go(func() { d.run(ctx, s.dialer, s.creds) })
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

type deviceState string

const (
	connecting   deviceState = "connecting"
	online       deviceState = "online"
	killed       deviceState = "killed"       // dropped abruptly, so the broker published its last-will
	disconnected deviceState = "disconnected" // said offline itself, then disconnected
)

type device struct {
	log       *slog.Logger
	downloads *http.Client
	stopped   chan struct{}

	// The fields below are owned by the run goroutine. Other goroutines reach
	// them only through do, which sends a function on cmds for it to run.
	cmds chan func()

	spec               DeviceSpec
	state              deviceState
	conn               Conn          // set only while online
	ota                <-chan []byte // the connection's update commands
	rollBackNextUpdate bool
	readings           *readingsLoop
	retryAt            time.Time
	backoff            time.Duration
}

var errStopped = errors.New("the simulator has stopped")

// do runs f on the Device's goroutine, between two of its steps.
func (d *device) do(ctx context.Context, f func() error) error {
	done := make(chan error, 1)
	select {
	case d.cmds <- func() { done <- f() }:
		return <-done
	case <-d.stopped:
		return errStopped
	case <-ctx.Done():
		return ctx.Err()
	}
}

func (d *device) run(ctx context.Context, dialer Dialer, creds Credentials) {
	defer close(d.stopped)
	opts := DialOptions{
		ClientID:    d.spec.ID,
		Credentials: creds,
		Will:        statusMessage(d.spec.ID, offlinePayload),
	}
	d.state, d.backoff = connecting, firstRetry
	d.readings = newReadingsLoop(d.spec, time.Now())
	for ctx.Err() == nil {
		switch d.state {
		case connecting:
			if wait := time.Until(d.retryAt); wait > 0 {
				d.idle(ctx, time.After(wait))
				continue
			}
			conn, err := d.connect(ctx, dialer, opts)
			if err != nil {
				if ctx.Err() == nil {
					d.log.Warn("connect failed", "err", err, "retry_in", d.backoff)
				}
				d.retryAt = time.Now().Add(d.backoff)
				d.backoff = min(2*d.backoff, maxRetry)
				continue
			}
			d.backoff = firstRetry
			d.goOnline(conn)
		case online:
			d.step(ctx)
		default:
			d.idle(ctx, nil)
		}
	}
	if d.state == online {
		d.goOffline()
	}
}

// connect dials the broker and subscribes to the Device's update commands, before it announces anything that
// could lead the backend to send one.
func (d *device) connect(ctx context.Context, dialer Dialer, opts DialOptions) (Conn, error) {
	conn, err := dialer.Dial(ctx, opts)
	if err != nil {
		return nil, err
	}
	if d.ota, err = conn.Subscribe(contract.Topic(d.spec.ID, contract.OTA), 1); err != nil {
		if closeErr := conn.Close(); closeErr != nil {
			d.log.Warn("disconnect failed", "err", closeErr)
		}
		return nil, fmt.Errorf("subscribe to update commands: %w", err)
	}
	return conn, nil
}

func (d *device) idle(ctx context.Context, wake <-chan time.Time) {
	select {
	case <-ctx.Done():
	case f := <-d.cmds:
		f()
	case <-wake:
	}
}

// down is true once the control API has killed or disconnected the Device.
func (d *device) down() bool { return d.state == killed || d.state == disconnected }

func (d *device) goOnline(conn Conn) {
	d.conn, d.state = conn, online
	d.announce()
	d.publish(statusMessage(d.spec.ID, onlinePayload))
	d.log.Info("online", "name", d.spec.Name)
	d.readings.publishAllAt(time.Now())
}

// step publishes the Readings that are due, then waits for the next one, a command, ctx or a lost connection.
func (d *device) step(ctx context.Context) {
	now := time.Now()
	if values := d.readings.due(now); len(values) > 0 {
		d.publish(Message{Topic: contract.Topic(d.spec.ID, contract.Readings), Payload: readingsPayload(now, values)})
	}
	var wake <-chan time.Time
	if next := d.readings.next(); !next.IsZero() {
		timer := time.NewTimer(time.Until(next))
		defer timer.Stop()
		wake = timer.C
	}
	select {
	case <-ctx.Done():
	case <-d.conn.Lost():
		d.log.Warn("connection lost, reconnecting")
		d.conn, d.state, d.retryAt = nil, connecting, time.Time{}
	case f := <-d.cmds:
		f()
	case payload := <-d.ota:
		d.update(ctx, payload)
	case <-wake:
	}
}

// The broker only publishes the last-will when a connection drops,
// so on a clean disconnect the Device has to say it's offline itself.
func (d *device) goOffline() {
	d.publish(statusMessage(d.spec.ID, offlinePayload))
	if err := d.conn.Close(); err != nil {
		d.log.Warn("disconnect failed", "err", err)
	}
	d.conn = nil
	d.log.Info("offline")
}

func (d *device) announce() {
	d.publish(Message{Topic: contract.Topic(d.spec.ID, contract.Announce), Payload: d.spec.announce(), Retained: true, QoS: 1})
}

func (d *device) publish(m Message) {
	if err := d.conn.Publish(m); err != nil {
		d.log.Warn("publish failed", "topic", m.Topic, "err", err)
	}
}

func readingsPayload(t time.Time, values map[string]any) []byte {
	data, _ := json.Marshal(struct {
		TS     int64          `json:"ts"`
		Values map[string]any `json:"values"`
	}{t.UnixMilli(), values}) // only numbers and bools, so this can't fail
	return data
}
