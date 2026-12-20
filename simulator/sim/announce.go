package sim

import "encoding/json"

func (d DeviceSpec) announce() []byte {
	type metric struct {
		Key      string     `json:"key"`
		Name     string     `json:"name"`
		Unit     string     `json:"unit,omitempty"`
		Kind     MetricKind `json:"kind"`
		Interval int        `json:"interval"`
	}
	type sensor struct {
		Key     string   `json:"key"`
		Metrics []metric `json:"metrics"`
	}
	msg := struct {
		Name     string   `json:"name"`
		Firmware string   `json:"firmware,omitempty"`
		Sensors  []sensor `json:"sensors"`
	}{Name: d.Name, Firmware: d.Firmware, Sensors: []sensor{}}
	for _, s := range d.Sensors {
		out := sensor{Key: s.Key, Metrics: []metric{}}
		for _, m := range s.Metrics {
			out.Metrics = append(out.Metrics, metric{m.Key, m.Name, m.Unit, m.Kind, int(m.Interval.Seconds())})
		}
		msg.Sensors = append(msg.Sensors, out)
	}
	data, _ := json.Marshal(msg) // plain structs, so this can't fail
	return data
}
