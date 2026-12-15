package sim_test

import (
	"context"
	"errors"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/francisco3ferraz/homestat/contract"
	"github.com/francisco3ferraz/homestat/simulator/sim"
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

// fakeBroker fails the test on any message, last-wills included, that breaks the contract.
type fakeBroker struct {
	t      *testing.T
	refuse int // refuse this many connection attempts first

	mu       sync.Mutex
	dials    []dial
	conns    []*fakeConn
	messages []published
}

func newFakeBroker(t *testing.T) *fakeBroker { return &fakeBroker{t: t} }

// recordLocked must be called with b.mu held.
func (b *fakeBroker) recordLocked(m sim.Message, clientID string) {
	if err := contract.Validate(kindOf(m.Topic), m.Payload); err != nil {
		b.t.Errorf("message on %s violates contract: %v\n%s", m.Topic, err, m.Payload)
	}
	b.messages = append(b.messages, published{Message: m, At: time.Now(), ClientID: clientID})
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

// subscription records how many messages the broker had received when the client subscribed, to check the order.
type subscription struct {
	ClientID string
	Topic    string
	QoS      byte
	After    int
}

func (b *fakeBroker) Subscriptions() []subscription {
	b.mu.Lock()
	defer b.mu.Unlock()
	var out []subscription
	for _, c := range b.conns {
		for topic, s := range c.subs {
			out = append(out, subscription{c.opts.ClientID, topic, s.qos, s.after})
		}
	}
	return out
}

// send delivers a message to every open connection subscribed to its topic, as the backend publishing it would.
// Like the real transport, it drops the message for a subscriber still busy with the last one.
func (b *fakeBroker) send(topic string, payload []byte) {
	if err := contract.Validate(kindOf(topic), payload); err != nil {
		b.t.Fatalf("test sends a message on %s that violates the contract: %v\n%s", topic, err, payload)
	}
	b.mu.Lock()
	defer b.mu.Unlock()
	for _, c := range b.conns {
		if s, ok := c.subs[topic]; ok && !c.closed {
			select {
			case s.ch <- payload:
			default:
			}
		}
	}
}

type fakeSub struct {
	qos   byte
	after int
	ch    chan []byte
}

type fakeConn struct {
	broker *fakeBroker
	opts   sim.DialOptions
	lost   chan struct{}
	closed bool
	subs   map[string]fakeSub
}

func (c *fakeConn) Subscribe(topic string, qos byte) (<-chan []byte, error) {
	c.broker.mu.Lock()
	defer c.broker.mu.Unlock()
	if c.closed {
		return nil, sim.ErrClosed
	}
	if c.subs == nil {
		c.subs = map[string]fakeSub{}
	}
	s := fakeSub{qos: qos, after: len(c.broker.messages), ch: make(chan []byte, 1)}
	c.subs[topic] = s
	return s.ch, nil
}

func (c *fakeConn) Publish(m sim.Message) error {
	c.broker.mu.Lock()
	defer c.broker.mu.Unlock()
	if c.closed {
		return sim.ErrClosed
	}
	c.broker.recordLocked(m, c.opts.ClientID)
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
		c.broker.recordLocked(c.opts.Will, "broker")
		close(c.lost)
	}
}

// kindOf is empty for a topic outside the contract, which Validate then rejects.
func kindOf(topic string) contract.Kind {
	for _, k := range contract.Kinds {
		if strings.HasPrefix(topic, contract.TopicPrefix) && strings.HasSuffix(topic, "/"+string(k)) {
			return k
		}
	}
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
