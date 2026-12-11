package main

import (
	"os"
	"testing"

	"github.com/francisco3ferraz/homestat/simulator/sim"
)

func env(vars map[string]string) func(string) string {
	return func(k string) string { return vars[k] }
}

func TestDeviceCredentialsAndBrokerComeFromTheEnvironment(t *testing.T) {
	cfg, err := loadConfig(nil, env(map[string]string{
		"SIM_BROKER_URL":      "tcp://mosquitto:1883",
		"SIM_HOME":            "/etc/homestat/home.yaml",
		"SIM_DEVICE_USERNAME": "device",
		"SIM_DEVICE_PASSWORD": "s3cret",
		"SIM_CONTROL_ADDR":    ":9000",
	}))
	if err != nil {
		t.Fatal(err)
	}
	want := config{BrokerURL: "tcp://mosquitto:1883", HomeFile: "/etc/homestat/home.yaml", ControlAddr: ":9000", Creds: sim.Credentials{Username: "device", Password: "s3cret"}}
	if cfg != want {
		t.Errorf("config = %+v, want %+v", cfg, want)
	}
}

func TestFlagsOverrideTheEnvironmentAndDefaultsApply(t *testing.T) {
	cfg, err := loadConfig([]string{"-home", "mine.yaml"}, env(map[string]string{"SIM_HOME": "ignored.yaml"}))
	if err != nil {
		t.Fatal(err)
	}
	if cfg.HomeFile != "mine.yaml" || cfg.BrokerURL != "tcp://localhost:1883" || cfg.ControlAddr != "localhost:8081" {
		t.Errorf("config = %+v", cfg)
	}
}

func TestShippedDefaultHomeLoads(t *testing.T) {
	data, err := os.ReadFile("../../homes/default.yaml")
	if err != nil {
		t.Fatal(err)
	}
	home, err := sim.LoadHome(data)
	if err != nil {
		t.Fatal(err)
	}
	if len(home.Devices) < 3 {
		t.Errorf("default home has %d devices, want a populated home", len(home.Devices))
	}
}
