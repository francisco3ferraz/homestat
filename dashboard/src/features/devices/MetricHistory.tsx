import { useEffect, useId, useState } from 'react'
import { api, type Device, type ReadingHistory, type SensorMetric } from '../../api/client'
import HistoryChart, { type Threshold } from '../../components/HistoryChart'
import { isHeld } from './device'
import ReadingValue from '../../components/ReadingValue'
import { applicableRules, describeCondition } from '../alerts/rules'
import { useHomeData } from '../../home/context'

// What the chart shows, kept together so the chart is always drawn over the range its Readings were loaded for.
type Loaded = { history: ReadingHistory; from: number; to: number }

/** One Metric of a Device over the page's range, or a note in its place while its Readings are held. */
export default function MetricHistory({ device, metric, span }: { device: Device; metric: SensorMetric; span: number }) {
  const headingId = useId()
  const { metrics, conflicts, rules, readings } = useHomeData()
  const held = isHeld(conflicts, device.id, metric.key)
  const definition = metrics?.find((m) => m.key === metric.key)
  const latest = readings[device.id]?.[metric.key]
  const unit = definition?.unit ?? metric.unit

  const thresholds: Threshold[] = applicableRules(rules, device, metric.key).flatMap((rule) => {
    const label = describeCondition(rule.condition, definition)
    const { threshold, min, max } = rule.condition
    return [threshold, min, max].filter((v) => v != null).map((value) => ({ value, label }))
  })

  return (
    <section aria-labelledby={headingId} className="rounded-2xl border border-line p-4">
      <header className="mb-2 flex items-baseline justify-between gap-3">
        <h3 id={headingId} className="text-sm font-medium">
          {definition?.name ?? metric.name}
          <span className="sr-only"> history</span>
        </h3>
        {!held && (
          <span className="text-lg tracking-tight tabular-nums">
            <ReadingValue reading={latest} unit={unit} />
          </span>
        )}
      </header>
      {held ? (
        <p className="grid h-36 place-items-center rounded-lg bg-sunk px-4 text-center text-sm text-muted">
          Held until the Metric Conflict is resolved
        </p>
      ) : (
        <Chart
          deviceId={device.id}
          metric={metric}
          span={span}
          kind={definition?.kind ?? metric.kind}
          unit={unit ?? ''}
          thresholds={thresholds}
          latestAt={latest?.receivedAt}
        />
      )}
    </section>
  )
}

type ChartProps = {
  deviceId: string
  metric: SensorMetric
  span: number
  kind: SensorMetric['kind']
  unit: string
  thresholds: Threshold[]
  /** When the latest Reading arrived: each new one reloads the chart, so it stays live like the rest of the page. */
  latestAt: string | undefined
}

function Chart({ deviceId, metric, span, kind, unit, thresholds, latestAt }: ChartProps) {
  const [loaded, setLoaded] = useState<Loaded>()
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let stale = false
    const to = Date.now()
    const from = to - span
    api
      .GET('/api/readings/history', {
        params: { query: { device: deviceId, metric: metric.key, from: new Date(from).toISOString(), to: new Date(to).toISOString() } },
      })
      .then(({ data }) => {
        if (stale) return
        setFailed(!data)
        if (data) setLoaded({ history: data, from, to })
      })
      .catch(() => !stale && setFailed(true))
    return () => {
      stale = true
    }
  }, [deviceId, metric.key, span, latestAt])

  if (failed) return <p className="text-sm text-fire">Couldn’t load the history. It loads again with the next Reading.</p>
  if (!loaded) return <div className="h-36" />
  return <HistoryChart {...loaded} kind={kind} unit={unit} intervalSeconds={metric.intervalSeconds} thresholds={thresholds} />
}
