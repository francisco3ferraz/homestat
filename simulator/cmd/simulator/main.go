// Command simulator runs a fake home against an MQTT broker.
package main

import (
	"context"
	"flag"
	"fmt"
	"io"
	"log/slog"
	"os"
	"os/signal"
	"syscall"

	"homestat/simulator/mqttconn"
	"homestat/simulator/sim"
)

type config struct {
	BrokerURL string
	HomeFile  string
	Creds     sim.Credentials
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
	slog.Info("simulating home", "devices", len(home.Devices), "broker", cfg.BrokerURL)
	sim.New(home, mqttconn.Dialer{BrokerURL: cfg.BrokerURL}, cfg.Creds, slog.Default()).Run(ctx)
	return nil
}
