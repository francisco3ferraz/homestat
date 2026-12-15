package contract_test

import (
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/francisco3ferraz/homestat/contract"
)

// The firmware's tests compare its messages byte for byte with these files, so validating them checks the firmware.
// They are listed rather than globbed, so a deleted or renamed file fails here instead of silently going unchecked.
func TestFirmwareMessages(t *testing.T) {
	for file, kind := range map[string]contract.Kind{
		"announce.json":       contract.Announce,
		"status-online.json":  contract.Status,
		"status-offline.json": contract.Status,
		"readings.json":       contract.Readings,
	} {
		t.Run(file, func(t *testing.T) {
			data, err := os.ReadFile(filepath.Join("..", "firmware", "test", "expected", file))
			if err != nil {
				t.Fatal(err)
			}
			if err := contract.Validate(kind, data); err != nil {
				t.Errorf("expected valid, got: %v", err)
			}
		})
	}
}

func TestGoldenExamples(t *testing.T) {
	for _, kind := range contract.Kinds {
		for _, want := range []string{"valid", "invalid"} {
			files, err := filepath.Glob(filepath.Join("examples", want, string(kind), "*.json"))
			if err != nil {
				t.Fatal(err)
			}
			if len(files) == 0 {
				t.Errorf("no %s examples for %s", want, kind)
			}
			for _, file := range files {
				name := string(kind) + "/" + want + "/" + strings.TrimSuffix(filepath.Base(file), ".json")
				t.Run(name, func(t *testing.T) {
					data, err := os.ReadFile(file)
					if err != nil {
						t.Fatal(err)
					}
					err = contract.Validate(kind, data)
					if want == "valid" && err != nil {
						t.Errorf("expected valid, got: %v", err)
					}
					if want == "invalid" && err == nil {
						t.Errorf("expected rejection, but it validated")
					}
				})
			}
		}
	}
}
