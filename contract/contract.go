// Package contract embeds the MQTT contract's JSON Schemas so Go code can
// validate the messages it sends or receives.
package contract

import (
	"bytes"
	"embed"
	"fmt"
	"regexp"
	"sync"

	"github.com/santhosh-tekuri/jsonschema/v6"
)

type Kind string

const (
	Announce Kind = "announce"
	Readings Kind = "readings"
	Status   Kind = "status"
	OTA      Kind = "ota"
)

var Kinds = []Kind{Announce, Readings, Status, OTA}

//go:embed schemas/*.schema.json
var schemaFiles embed.FS

var compiled = sync.OnceValues(func() (map[Kind]*jsonschema.Schema, error) {
	c := jsonschema.NewCompiler()
	c.AssertFormat()
	schemas := make(map[Kind]*jsonschema.Schema, len(Kinds))
	for _, kind := range Kinds {
		path := "schemas/" + string(kind) + ".schema.json"
		data, err := schemaFiles.ReadFile(path)
		if err != nil {
			return nil, err
		}
		doc, err := jsonschema.UnmarshalJSON(bytes.NewReader(data))
		if err != nil {
			return nil, fmt.Errorf("%s: %w", path, err)
		}
		if err := c.AddResource(path, doc); err != nil {
			return nil, err
		}
		if schemas[kind], err = c.Compile(path); err != nil {
			return nil, err
		}
	}
	return schemas, nil
})

func Validate(kind Kind, payload []byte) error {
	schemas, err := compiled()
	if err != nil {
		return fmt.Errorf("contract: compiling schemas: %w", err)
	}
	schema, ok := schemas[kind]
	if !ok {
		return fmt.Errorf("contract: unknown message kind %q", kind)
	}
	doc, err := jsonschema.UnmarshalJSON(bytes.NewReader(payload))
	if err != nil {
		return fmt.Errorf("contract: %s is not JSON: %w", kind, err)
	}
	return schema.Validate(doc)
}

const TopicPrefix = "homestat/devices/"

func Topic(deviceID string, kind Kind) string {
	return TopicPrefix + deviceID + "/" + string(kind)
}

// A Device ID is its MAC address as 12 lowercase hex digits, without separators.
var DeviceIDPattern = regexp.MustCompile(`^[0-9a-f]{12}$`)
