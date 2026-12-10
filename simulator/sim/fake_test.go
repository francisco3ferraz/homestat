package sim_test

import (
	"context"
	"errors"
	"strings"
	"sync"
	"testing"
	"time"

	"homestat/contract"
	"homestat/simulator/sim"
)

// At is synctest's fake time, so tests can assert exact cadences.
type published struct {
	sim.Message
	At       time.Time
	ClientID string // "broker" for a last-will
}

type dial struct {
	sim.DialOptions
	At time.Time
}

type fakeBroker struct {
	refuse int // refuse this many connection attempts first

	mu       sync.Mutex
	dials    []dial
	conns    []*fakeConn
	messages []published
}

func (b *fakeBroker) Dial(_ context.Context, opts sim.DialOptions) (sim.Conn, error) {
	b.mu.Lock()
	defer b.mu.Unlock()
	b.dials = append(b.dials, dial{opts, time.Now()})
	if b.refuse > 0 {
		b.refuse--
		return nil, errors.New("connection refused")
	}
	c := &fakeConn{broker: b, opts: opts, lost: make(chan struct{})}
	b.conns = append(b.conns, c)
	return c, nil
}

func (b *fakeBroker) Messages() []published {
	b.mu.Lock()
	defer b.mu.Unlock()
	return append([]published(nil), b.messages...)
}

func (b *fakeBroker) Dials() []dial {
	b.mu.Lock()
	defer b.mu.Unlock()
	return append([]dial(nil), b.dials...)
}

func (b *fakeBroker) allClosed() bool {
	b.mu.Lock()
	defer b.mu.Unlock()
	for _, c := range b.conns {
		if !c.closed {
			return false
		}
	}
	return true
}

func (b *fakeBroker) dropAll() {
	b.mu.Lock()
	defer b.mu.Unlock()
	for _, c := range b.conns {
		c.endLocked(true)
	}
}

type fakeConn struct {
	broker *fakeBroker
	opts   sim.DialOptions
	lost   chan struct{}
	closed bool
}

func (c *fakeConn) Publish(m sim.Message) error {
	c.broker.mu.Lock()
	defer c.broker.mu.Unlock()
	if c.closed {
		return sim.ErrClosed
	}
	c.broker.messages = append(c.broker.messages, published{Message: m, At: time.Now(), ClientID: c.opts.ClientID})
	return nil
}

func (c *fakeConn) Lost() <-chan struct{} { return c.lost }
func (c *fakeConn) Close() error          { return c.end(false) }
func (c *fakeConn) Kill() error           { return c.end(true) }

func (c *fakeConn) end(abrupt bool) error {
	c.broker.mu.Lock()
	defer c.broker.mu.Unlock()
	if c.closed {
		return sim.ErrClosed
	}
	c.endLocked(abrupt)
	return nil
}

// Like a real broker, an abrupt end publishes the last-will and a clean one doesn't.
func (c *fakeConn) endLocked(abrupt bool) {
	if c.closed {
		return
	}
	c.closed = true
	if abrupt {
		c.broker.messages = append(c.broker.messages, published{Message: c.opts.Will, At: time.Now(), ClientID: "broker"})
		close(c.lost)
	}
}

func assertAllValid(t *testing.T, msgs []published) {
	t.Helper()
	for _, m := range msgs {
		if err := contract.Validate(kindOf(t, m.Topic), m.Payload); err != nil {
			t.Errorf("message on %s violates contract: %v\n%s", m.Topic, err, m.Payload)
		}
	}
}

func kindOf(t *testing.T, topic string) contract.Kind {
	t.Helper()
	for _, k := range contract.Kinds {
		if strings.HasPrefix(topic, contract.TopicPrefix) && strings.HasSuffix(topic, "/"+string(k)) {
			return k
		}
	}
	t.Fatalf("topic %q is not a contract topic", topic)
	return ""
}

func onTopic(msgs []published, topic string) []published {
	var out []published
	for _, m := range msgs {
		if m.Topic == topic {
			out = append(out, m)
		}
	}
	return out
}
