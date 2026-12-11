import { useEffect, useState } from 'react'
import { api, type Device, type Metric, type MetricKind, type ReadingHistory } from './api/client'
import HistoryChart, { type Threshold } from './HistoryChart.tsx'
import { applicableRules, describeCondition } from './rules'
import { describeUnit } from './units'
import type { Home } from './useHome'

const hour = 3_600_000
const ranges = [
  { label: '1h', span: hour },
  { label: '24h', span: 24 * hour },
  { label: '7d', span: 7 * 24 * hour },
  { label: '30d', span: 30 * 24 * hour },
  { label: '1y', span: 365 * 24 * hour },
]

type Props = {
  devices: Device[]
  metrics: Metric[]
  home: Home
}

// What the chart shows, kept together so a slow response never pairs one Metric's Readings with another's unit.
type Loaded = {
  deviceId: string
  metric: string
  history: ReadingHistory
  from: number
  to: number
  kind: MetricKind
  unit: string
  intervalSeconds: number
}

export default function History({ devices, metrics, home }: Props) {
  const charted = devices.filter((d) => d.sensors.length > 0)
  const [deviceId, setDeviceId] = useState<string>()
  const [metricKey, setMetricKey] = useState<string>()
  const [span, setSpan] = useState(24 * hour)
  const [loaded, setLoaded] = useState<Loaded>()
  const [failed, setFailed] = useState(false)

  const device = charted.find((d) => d.id === deviceId) ?? charted[0]
  const deviceMetrics = device?.sensors.flatMap((s) => s.metrics) ?? []
  const sensorMetric = deviceMetrics.find((m) => m.key === metricKey) ?? deviceMetrics[0]
  const definition = metrics.find((m) => m.key === sensorMetric?.key)
  const id = device?.id
  const key = sensorMetric?.key
  const kind = definition?.kind ?? sensorMetric?.kind ?? 'numeric'
  const unit = describeUnit(definition?.unit ?? sensorMetric?.unit ?? null, kind)
  const intervalSeconds = sensorMetric?.intervalSeconds ?? 30
  // The lines a Reading would cross to start an Alert, from the rules that apply to the charted Device and Metric.
  function thresholds({ deviceId, metric }: Loaded): Threshold[] {
    const charted = devices.find((d) => d.id === deviceId)
    const definition = metrics.find((m) => m.key === metric)
    if (!charted) return []
    return applicableRules(home.rules, charted, metric).flatMap((rule) => {
      const label = describeCondition(rule.condition, definition)
      const { threshold, min, max } = rule.condition
      return [threshold, min, max].filter((v) => v != null).map((value) => ({ value, label }))
    })
  }

  // A new Reading of the charted Metric reloads the chart, so it stays live like the rest of the page.
  const latest = id && key ? home.readings[id]?.[key]?.receivedAt : undefined

  useEffect(() => {
    if (!id || !key) return
    let stale = false
    const to = Date.now()
    const from = to - span
    api
      .GET('/api/readings/history', {
        params: {
          query: { device: id, metric: key, from: new Date(from).toISOString(), to: new Date(to).toISOString() },
        },
      })
      .then(({ data }) => {
        if (stale) return
        setFailed(!data)
        if (data) setLoaded({ deviceId: id, metric: key, history: data, from, to, kind, unit, intervalSeconds })
      })
      .catch(() => !stale && setFailed(true))
    return () => {
      stale = true
    }
  }, [id, key, span, latest, kind, unit, intervalSeconds])

  return (
    <section aria-labelledby="history-heading">
      <h1 id="history-heading">History</h1>
      {charted.length === 0 ? (
        <p>No Devices with Metrics yet.</p>
      ) : (
        <>
          <div className="controls">
            <label>
              Device{' '}
              <select value={device.id} onChange={(e) => setDeviceId(e.target.value)}>
                {charted.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name ?? d.id}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Metric{' '}
              <select value={sensorMetric.key} onChange={(e) => setMetricKey(e.target.value)}>
                {deviceMetrics.map((m) => (
                  <option key={m.key} value={m.key}>
                    {metrics.find((d) => d.key === m.key)?.name ?? m.name}
                  </option>
                ))}
              </select>
            </label>
            <div role="group" aria-label="Range" className="range">
              {ranges.map((r) => (
                <button key={r.label} type="button" aria-pressed={r.span === span} onClick={() => setSpan(r.span)}>
                  {r.label}
                </button>
              ))}
            </div>
          </div>
          {failed && (
            <p role="alert" className="error">
              Couldn't load the history. It loads again with the next Reading.
            </p>
          )}
          {loaded && <HistoryChart {...loaded} thresholds={thresholds(loaded)} />}
        </>
      )}
    </section>
  )
}
