package sim

import (
	"context"
	"errors"
)

type Message struct {
	Topic    string
	Payload  []byte
	Retained bool
	QoS      byte
}

type DialOptions struct {
	ClientID string
	Credentials
	Will Message // the broker publishes this if the connection drops
}

type Credentials struct {
	Username string
	Password string
}

type Dialer interface {
	Dial(ctx context.Context, opts DialOptions) (Conn, error)
}

type Conn interface {
	Publish(Message) error
	// Subscribe returns the payloads of the messages on topic. It holds one at a time: a message that arrives while
	// the last one is still waiting is dropped.
	Subscribe(topic string, qos byte) (<-chan []byte, error)
	// Lost is closed if the connection drops without Close or Kill being called.
	Lost() <-chan struct{}
	// Close disconnects cleanly, so the broker discards the last-will.
	Close() error
	// Kill drops the socket without saying goodbye, so the broker publishes the last-will.
	Kill() error
}

var ErrClosed = errors.New("connection closed")
