package sim

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net/http"
	"time"
)

// Handler serves the control API, which makes the simulated home misbehave on demand.
func (s *Simulator) Handler() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /devices", s.listDevices)
	mux.HandleFunc("POST /devices/{id}/kill", s.act(http.StatusNoContent, (*device).kill))
	mux.HandleFunc("POST /devices/{id}/disconnect", s.act(http.StatusNoContent, (*device).disconnectOnRequest))
	// Accepted, not done: the Device reconnects in the background, retrying if the broker is down.
	mux.HandleFunc("POST /devices/{id}/revive", s.act(http.StatusAccepted, (*device).revive))
	mux.HandleFunc("POST /devices/{id}/metrics/{key}/anomaly", s.act(http.StatusNoContent, (*device).injectAnomaly))
	return mux
}

type deviceView struct {
	ID      string       `json:"id"`
	Name    string       `json:"name"`
	State   deviceState  `json:"state"`
	Sensors []sensorView `json:"sensors"`
}

type sensorView struct {
	Key     string       `json:"key"`
	Metrics []metricView `json:"metrics"`
}

type metricView struct {
	Key   string     `json:"key"`
	Name  string     `json:"name"`
	Unit  string     `json:"unit,omitempty"`
	Kind  MetricKind `json:"kind"`
	Value any        `json:"value,omitempty"`
	// When the anomaly on the Metric ends and it returns to its baseline.
	AnomalyUntil *time.Time `json:"anomalyUntil,omitempty"`
}

func (d *device) view() deviceView {
	v := deviceView{ID: d.spec.ID, Name: d.spec.Name, State: d.state, Sensors: []sensorView{}}
	for _, s := range d.spec.Sensors {
		sv := sensorView{Key: s.Key, Metrics: []metricView{}}
		for _, m := range s.Metrics {
			mv := metricView{Key: m.Key, Name: m.Name, Unit: m.Unit, Kind: m.Kind}
			if st := d.readings.metric(m.Key); st != nil {
				mv.Value = st.last
				if st.anomaly != nil {
					until := st.anomaly.end.UTC()
					mv.AnomalyUntil = &until
				}
			}
			sv.Metrics = append(sv.Metrics, mv)
		}
		v.Sensors = append(v.Sensors, sv)
	}
	return v
}

func (s *Simulator) listDevices(w http.ResponseWriter, r *http.Request) {
	list := []deviceView{}
	for _, d := range s.devices {
		err := d.do(r.Context(), func() error {
			list = append(list, d.view())
			return nil
		})
		if err != nil {
			writeError(w, err)
			return
		}
	}
	writeJSON(w, http.StatusOK, list)
}

// act runs f on the Device named in the path and answers with status if it succeeds.
func (s *Simulator) act(status int, f func(*device, *http.Request) error) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		d, ok := s.byID[r.PathValue("id")]
		if !ok {
			writeError(w, notFound("no simulated device %s", r.PathValue("id")))
			return
		}
		// Read the body here, so a slow client can't hold up the Device.
		body, err := io.ReadAll(http.MaxBytesReader(w, r.Body, 1<<16))
		if err != nil {
			writeError(w, badRequest("reading the body: %v", err))
			return
		}
		r.Body = io.NopCloser(bytes.NewReader(body))
		if err := d.do(r.Context(), func() error { return f(d, r) }); err != nil {
			writeError(w, err)
			return
		}
		w.WriteHeader(status)
	}
}

func (d *device) kill(*http.Request) error {
	if d.state == killed || d.state == disconnected {
		return conflict("device is already %s", d.state)
	}
	if d.state == online {
		if err := d.conn.Kill(); err != nil {
			d.log.Warn("kill failed", "err", err)
		}
		d.conn = nil
		d.log.Info("killed")
	}
	d.state = killed
	return nil
}

func (d *device) disconnectOnRequest(*http.Request) error {
	if d.state == killed || d.state == disconnected {
		return conflict("device is already %s", d.state)
	}
	if d.state == online {
		d.disconnect()
	}
	d.state = disconnected
	return nil
}

func (d *device) revive(*http.Request) error {
	if d.state != killed && d.state != disconnected {
		return conflict("device is %s, not killed or disconnected", d.state)
	}
	d.state, d.retryAt, d.backoff = connecting, time.Time{}, firstRetry
	return nil
}

func (d *device) injectAnomaly(r *http.Request) error {
	var body struct {
		Value    any       `json:"value"`
		Curve    []float64 `json:"curve"`
		Duration string    `json:"duration"`
	}
	if err := decodeJSON(r, &body); err != nil {
		return err
	}
	m := d.readings.metric(r.PathValue("key"))
	if m == nil {
		return notFound("device %s has no metric %s", d.spec.ID, r.PathValue("key"))
	}
	duration, err := time.ParseDuration(body.Duration)
	if err != nil || duration <= 0 {
		return badRequest("duration must be positive, such as \"2m\" or \"30s\"")
	}
	now := time.Now()
	a := anomaly{start: now, end: now.Add(duration)}
	switch {
	case (body.Value == nil) == (body.Curve == nil):
		return badRequest("give either a value or a curve")
	case m.boolean != nil && body.Curve != nil:
		return badRequest("%s is a boolean metric, so it takes a value, not a curve", m.spec.Key)
	case m.boolean != nil:
		v, ok := body.Value.(bool)
		if !ok {
			return badRequest("%s is a boolean metric, so its value must be true or false", m.spec.Key)
		}
		a.curve = []float64{0}
		if v {
			a.curve[0] = 1
		}
	case body.Curve != nil:
		if len(body.Curve) < 2 {
			return badRequest("a curve needs at least two values; use value to hold one")
		}
		a.curve = body.Curve
	default:
		v, ok := body.Value.(float64)
		if !ok {
			return badRequest("%s is a numeric metric, so its value must be a number", m.spec.Key)
		}
		a.curve = []float64{v}
	}
	m.inject(a)
	d.log.Info("anomaly injected", "metric", m.spec.Key, "until", a.end)
	return nil
}

func decodeJSON(r *http.Request, v any) error {
	dec := json.NewDecoder(r.Body)
	dec.DisallowUnknownFields()
	if err := dec.Decode(v); err != nil {
		return badRequest("invalid JSON body: %v", err)
	}
	return nil
}

type apiError struct {
	status int
	msg    string
}

func (e apiError) Error() string { return e.msg }

func notFound(format string, args ...any) error {
	return apiError{http.StatusNotFound, fmt.Sprintf(format, args...)}
}

func conflict(format string, args ...any) error {
	return apiError{http.StatusConflict, fmt.Sprintf(format, args...)}
}

func badRequest(format string, args ...any) error {
	return apiError{http.StatusBadRequest, fmt.Sprintf(format, args...)}
}

func writeJSON(w http.ResponseWriter, status int, v any) {
	w.Header().Set("Content-Type", "application/json")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(v) // the client went away; nothing left to tell it
}

func writeError(w http.ResponseWriter, err error) {
	status := http.StatusInternalServerError
	var api apiError
	switch {
	case errors.As(err, &api):
		status = api.status
	case errors.Is(err, errStopped):
		status = http.StatusServiceUnavailable
	}
	http.Error(w, err.Error(), status)
}
