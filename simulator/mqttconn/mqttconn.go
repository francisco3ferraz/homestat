// Package mqttconn connects simulated Devices to an MQTT 3.1.1 broker, the
// protocol version ESP32 clients speak.
package mqttconn

import (
	"context"
	"fmt"
	"net"
	"net/url"
	"sync"
	"time"

	paho "github.com/eclipse/paho.mqtt.golang"

	"github.com/francisco3ferraz/homestat/simulator/sim"
)

const timeout = 10 * time.Second

type Dialer struct {
	BrokerURL string
}

func (d Dialer) Dial(ctx context.Context, opts sim.DialOptions) (sim.Conn, error) {
	u, err := url.Parse(d.BrokerURL)
	if err != nil || (u.Scheme != "tcp" && u.Scheme != "mqtt") || u.Host == "" {
		return nil, fmt.Errorf("broker url %q: want tcp://host:port", d.BrokerURL)
	}
	c := &conn{lost: make(chan struct{})}
	o := paho.NewClientOptions().
		AddBroker(d.BrokerURL).
		SetClientID(opts.ClientID).
		SetUsername(opts.Username).
		SetPassword(opts.Password).
		SetBinaryWill(opts.Will.Topic, opts.Will.Payload, opts.Will.QoS, opts.Will.Retained).
		SetCleanSession(true).
		SetAutoReconnect(false). // the Device reconnects itself, so it can announce again
		SetConnectTimeout(timeout).
		SetKeepAlive(30 * time.Second).
		SetConnectionLostHandler(func(paho.Client, error) { c.markLost() }).
		// Dial the socket ourselves so Kill can drop it without saying goodbye.
		SetCustomOpenConnectionFn(func(uri *url.URL, _ paho.ClientOptions) (net.Conn, error) {
			d := net.Dialer{Timeout: timeout}
			raw, err := d.DialContext(ctx, "tcp", uri.Host)
			c.mu.Lock()
			c.raw = raw
			c.mu.Unlock()
			return raw, err
		})
	c.client = paho.NewClient(o)
	tok := c.client.Connect()
	tok.Wait()
	if err := tok.Error(); err != nil {
		return nil, fmt.Errorf("connect to %s: %w", d.BrokerURL, err)
	}
	return c, nil
}

type conn struct {
	client paho.Client
	lost   chan struct{}

	mu     sync.Mutex
	raw    net.Conn
	ended  bool // closed or killed by us, rather than lost
	isLost bool
}

func (c *conn) Publish(m sim.Message) error {
	tok := c.client.Publish(m.Topic, m.QoS, m.Retained, m.Payload)
	if !tok.WaitTimeout(timeout) {
		return fmt.Errorf("publish to %s: timed out", m.Topic)
	}
	return tok.Error()
}

func (c *conn) Subscribe(topic string, qos byte) (<-chan []byte, error) {
	ch := make(chan []byte, 1)
	tok := c.client.Subscribe(topic, qos, func(_ paho.Client, m paho.Message) {
		// Paho waits for this handler before it reads the next packet, so it must not block.
		select {
		case ch <- m.Payload():
		default:
		}
	})
	if !tok.WaitTimeout(timeout) {
		return nil, fmt.Errorf("subscribe to %s: timed out", topic)
	}
	if err := tok.Error(); err != nil {
		return nil, fmt.Errorf("subscribe to %s: %w", topic, err)
	}
	return ch, nil
}

func (c *conn) Lost() <-chan struct{} { return c.lost }

func (c *conn) Close() error {
	if !c.end() {
		return sim.ErrClosed
	}
	c.client.Disconnect(250)
	return nil
}

func (c *conn) Kill() error {
	if !c.end() {
		return sim.ErrClosed
	}
	c.mu.Lock()
	raw := c.raw
	c.mu.Unlock()
	err := raw.Close()
	c.client.Disconnect(0)
	return err
}

// end returns false if the connection had already ended.
func (c *conn) end() bool {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.ended {
		return false
	}
	c.ended = true
	return true
}

func (c *conn) markLost() {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.ended || c.isLost {
		return
	}
	c.isLost = true
	close(c.lost)
}
