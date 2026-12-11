package mqttconn_test

import (
	"context"
	"fmt"
	"log/slog"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	paho "github.com/eclipse/paho.mqtt.golang"
	mochi "github.com/mochi-mqtt/server/v2"
	"github.com/mochi-mqtt/server/v2/hooks/auth"
	"github.com/mochi-mqtt/server/v2/listeners"

	"github.com/francisco3ferraz/homestat/contract"
	"github.com/francisco3ferraz/homestat/simulator/mqttconn"
	"github.com/francisco3ferraz/homestat/simulator/sim"
)

var (
	observers atomic.Int64
	quiet     = slog.New(slog.DiscardHandler)
)

var deviceCreds = sim.Credentials{Username: "device", Password: "s3cret"}

func startBroker(t *testing.T) (url string, stop func()) {
	t.Helper()
	server := mochi.New(&mochi.Options{InlineClient: true, Logger: slog.New(slog.DiscardHandler)})
	err := server.AddHook(new(auth.Hook), &auth.Options{Ledger: &auth.Ledger{Auth: auth.AuthRules{
		{Username: "device", Password: "s3cret", Allow: true},
		{Username: "observer", Password: "observer", Allow: true},
	}}})
	if err != nil {
		t.Fatal(err)
	}
	tcp := listeners.NewTCP(listeners.Config{ID: "tcp", Address: "127.0.0.1:0"})
	if err := server.AddListener(tcp); err != nil {
		t.Fatal(err)
	}
	if err := server.Serve(); err != nil {
		t.Fatal(err)
	}
	stop = sync.OnceFunc(func() { server.Close() })
	t.Cleanup(stop)
	return "tcp://" + tcp.Address(), stop
}

type received struct {
	topic    string
	payload  string
	retained bool
}

type observer struct {
	mu   sync.Mutex
	msgs []received
}

func observe(t *testing.T, url string) *observer {
	t.Helper()
	o := &observer{}
	client := paho.NewClient(paho.NewClientOptions().AddBroker(url).SetClientID(fmt.Sprintf("observer-%d", observers.Add(1))).SetUsername("observer").SetPassword("observer"))
	if tok := client.Connect(); tok.Wait() && tok.Error() != nil {
		t.Fatal(tok.Error())
	}
	t.Cleanup(func() { client.Disconnect(0) })
	tok := client.Subscribe(contract.TopicPrefix+"#", 1, func(_ paho.Client, m paho.Message) {
		o.mu.Lock()
		defer o.mu.Unlock()
		o.msgs = append(o.msgs, received{m.Topic(), string(m.Payload()), m.Retained()})
	})
	if tok.Wait() && tok.Error() != nil {
		t.Fatal(tok.Error())
	}
	return o
}

func (o *observer) waitFor(t *testing.T, what string, match func(received) bool) received {
	t.Helper()
	deadline := time.Now().Add(5 * time.Second)
	for time.Now().Before(deadline) {
		o.mu.Lock()
		for _, m := range o.msgs {
			if match(m) {
				o.mu.Unlock()
				return m
			}
		}
		o.mu.Unlock()
		time.Sleep(10 * time.Millisecond)
	}
	t.Fatalf("never received %s; got %v", what, o.all())
	return received{}
}

func (o *observer) all() []received {
	o.mu.Lock()
	defer o.mu.Unlock()
	return append([]received(nil), o.msgs...)
}

func on(topic string) func(received) bool {
	return func(m received) bool { return m.topic == topic }
}

const home = `
devices:
  - id: a4cf12000101
    name: Kitchen
    sensors:
      - key: dht11
        metrics: [{profile: temperature}, {profile: humidity}]
      - key: pir
        metrics: [{profile: motion}]
`

func TestSimulatedHomeOverMQTT(t *testing.T) {
	url, _ := startBroker(t)
	live := observe(t, url)
	h, err := sim.LoadHome([]byte(home))
	if err != nil {
		t.Fatal(err)
	}
	ctx, cancel := context.WithCancel(t.Context())
	done := make(chan struct{})
	go func() { sim.New(h, mqttconn.Dialer{BrokerURL: url}, deviceCreds, quiet).Run(ctx); close(done) }()

	const base = "homestat/devices/a4cf12000101/"
	live.waitFor(t, "announce", on(base+"announce"))
	live.waitFor(t, "online", func(m received) bool { return m.topic == base+"status" && m.payload == `{"state":"online"}` })
	live.waitFor(t, "readings", on(base+"readings"))

	// Someone subscribing later still learns about the Device from retained messages.
	late := observe(t, url)
	if m := late.waitFor(t, "retained announce", on(base+"announce")); !m.retained {
		t.Errorf("announce was not retained")
	}
	if m := late.waitFor(t, "retained status", on(base+"status")); !m.retained || m.payload != `{"state":"online"}` {
		t.Errorf("late subscriber got status %s retained=%v, want retained online", m.payload, m.retained)
	}

	cancel()
	<-done
	live.waitFor(t, "offline on clean stop", func(m received) bool { return m.topic == base+"status" && m.payload == `{"state":"offline"}` })

	for _, m := range live.all() {
		kind := contract.Kind(m.topic[strings.LastIndex(m.topic, "/")+1:])
		if err := contract.Validate(kind, []byte(m.payload)); err != nil {
			t.Errorf("message on %s violates contract: %v\n%s", m.topic, err, m.payload)
		}
	}
}

func dialDevice(t *testing.T, url, id string, creds sim.Credentials) (sim.Conn, error) {
	t.Helper()
	return mqttconn.Dialer{BrokerURL: url}.Dial(t.Context(), sim.DialOptions{
		ClientID:    id,
		Credentials: creds,
		Will:        sim.Message{Topic: contract.Topic(id, contract.Status), Payload: []byte(`{"state":"offline"}`), Retained: true, QoS: 1},
	})
}

func TestKilledConnectionFiresTheLastWill(t *testing.T) {
	url, _ := startBroker(t)
	watch := observe(t, url)
	conn, err := dialDevice(t, url, "a4cf12000102", deviceCreds)
	if err != nil {
		t.Fatal(err)
	}
	if err := conn.Publish(sim.Message{Topic: "homestat/devices/a4cf12000102/status", Payload: []byte(`{"state":"online"}`), Retained: true, QoS: 1}); err != nil {
		t.Fatal(err)
	}
	watch.waitFor(t, "online", func(m received) bool { return m.payload == `{"state":"online"}` })

	if err := conn.Kill(); err != nil {
		t.Fatal(err)
	}
	watch.waitFor(t, "last-will offline", func(m received) bool { return m.payload == `{"state":"offline"}` })
	select {
	case <-conn.Lost():
		t.Errorf("Lost fired for a connection we killed ourselves")
	default:
	}
}

func TestWrongPasswordIsRefused(t *testing.T) {
	url, _ := startBroker(t)
	if _, err := dialDevice(t, url, "a4cf12000103", sim.Credentials{Username: "device", Password: "wrong"}); err == nil {
		t.Fatal("connected with the wrong password")
	}
}

func TestBrokerGoingAwayIsReportedAsLost(t *testing.T) {
	url, stopBroker := startBroker(t)
	conn, err := dialDevice(t, url, "a4cf12000104", deviceCreds)
	if err != nil {
		t.Fatal(err)
	}
	stopBroker()
	select {
	case <-conn.Lost():
	case <-time.After(5 * time.Second):
		t.Fatal("Lost never fired after the broker closed")
	}
}
