package contract_test

import (
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/francisco3ferraz/homestat/contract"
)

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
