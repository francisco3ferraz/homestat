// Command simulator runs a fake home against an MQTT broker.
package main

import (
	"context"
	"errors"
	"flag"
	"fmt"
	"io"
	"log/slog"
	"net"
	"net/http"
	"os"
	"os/signal"
	"syscall"
	"time"

	"github.com/francisco3ferraz/homestat/simulator/mqttconn"
	"github.com/francisco3ferraz/homestat/simulator/sim"
)

type config struct {
	BrokerURL   string
	HomeFile    string
	ControlAddr string
	Creds       sim.Credentials
}

func loadConfig(args []string, getenv func(string) string) (config, error) {
	or := func(key, fallback string) string {
		if v := getenv(key); v != "" {
			return v
		}
		return fallback
	}
	cfg := config{Creds: sim.Credentials{Username: getenv("SIM_DEVICE_USERNAME"), Password: getenv("SIM_DEVICE_PASSWORD")}}
	fs := flag.NewFlagSet("simulator", flag.ContinueOnError)
	fs.SetOutput(io.Discard)
	fs.StringVar(&cfg.HomeFile, "home", or("SIM_HOME", "homes/default.yaml"), "YAML home definition")
	fs.StringVar(&cfg.BrokerURL, "broker", or("SIM_BROKER_URL", "tcp://localhost:1883"), "MQTT broker URL")
	// The control API has no login, so by default only this machine can reach it.
	fs.StringVar(&cfg.ControlAddr, "control", or("SIM_CONTROL_ADDR", "localhost:8081"), "address the HTTP control API listens on")
	if err := fs.Parse(args); err != nil {
		return config{}, err
	}
	return cfg, nil
}

func main() {
	if err := run(); err != nil {
		fmt.Fprintln(os.Stderr, "simulator:", err)
		os.Exit(1)
	}
}

func run() error {
	cfg, err := loadConfig(os.Args[1:], os.Getenv)
	if err != nil {
		return err
	}
	data, err := os.ReadFile(cfg.HomeFile)
	if err != nil {
		return err
	}
	home, err := sim.LoadHome(data)
	if err != nil {
		return err
	}
	if cfg.Creds.Username == "" {
		slog.Warn("SIM_DEVICE_USERNAME is empty: connecting anonymously")
	}
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()
	downloads := &http.Client{Timeout: 2 * time.Minute}
	simulator := sim.New(home, mqttconn.Dialer{BrokerURL: cfg.BrokerURL}, cfg.Creds, downloads, slog.Default())
	listener, err := net.Listen("tcp", cfg.ControlAddr)
	if err != nil {
		return fmt.Errorf("control api: %w", err)
	}
	server := &http.Server{Handler: simulator.Handler(), ReadHeaderTimeout: 10 * time.Second}
	served := make(chan error, 1)
	go func() { served <- server.Serve(listener) }()

	slog.Info("simulating home", "devices", len(home.Devices), "broker", cfg.BrokerURL, "control_api", listener.Addr().String())
	simulator.Run(ctx)

	shutdown, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	if err := server.Shutdown(shutdown); err != nil {
		return fmt.Errorf("control api: %w", err)
	}
	if err := <-served; !errors.Is(err, http.ErrServerClosed) {
		return fmt.Errorf("control api: %w", err)
	}
	return nil
}
