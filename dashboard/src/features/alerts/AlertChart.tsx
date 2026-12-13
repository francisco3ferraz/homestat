import { useEffect, useState } from 'react'
import { api, type Alert, type ReadingHistory } from '../../api/client'
import HistoryChart, { type Threshold } from '../../components/HistoryChart'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import { formatTime } from '../../lib/time'
import { describeCondition } from './rules'

const halfHour = 30 * 60_000

type Loaded = { history: ReadingHistory; from: number; to: number; end: number }

/** The Alert's Metric on its Device around the Alert, in a panel of its own. */
export default function AlertChart({ alert }: { alert: Alert }) {
  const { metrics } = useHomeData()
  const name = metrics?.find((m) => m.key === alert.metric)?.name ?? alert.metric
  return (
    <Panel title={`${name} around this Alert`}>
      <div className="px-5 py-4">
        <AlertPeriodChart alert={alert} />
      </div>
    </Panel>
  )
}

/** The Alert's Metric on its Device, from a while before the condition started holding to a while after it resolved. */
export function AlertPeriodChart({ alert }: { alert: Alert }) {
  const { metrics, devices, readings } = useHomeData()
  const definition = metrics?.find((m) => m.key === alert.metric)
  const device = devices?.find((d) => d.id === alert.deviceId)
  const sensorMetric = device?.sensors.flatMap((s) => s.metrics).find((m) => m.key === alert.metric)
  // While the Alert is open its period runs to now, so each new Reading redraws the chart.
  const latestAt = alert.resolvedAt ? undefined : readings[alert.deviceId]?.[alert.metric]?.receivedAt
  const [loaded, setLoaded] = useState<Loaded>()
  const [failed, setFailed] = useState(false)
  const forgotten = devices !== undefined && device === undefined

  useEffect(() => {
    if (forgotten) return
    let stale = false
    const now = Date.now()
    const start = Date.parse(alert.startedAt)
    const end = alert.resolvedAt ? Date.parse(alert.resolvedAt) : now
    const pad = Math.max((end - start) / 2, halfHour)
    const from = start - pad
    const to = Math.min(end + pad, now)
    api
      .GET('/api/readings/history', {
        params: {
          query: { device: alert.deviceId, metric: alert.metric, from: new Date(from).toISOString(), to: new Date(to).toISOString() },
        },
      })
      .then(({ data }) => {
        if (stale) return
        setFailed(!data)
        if (data) setLoaded({ history: data, from, to, end })
      })
      .catch(() => !stale && setFailed(true))
    return () => {
      stale = true
    }
  }, [forgotten, alert.deviceId, alert.metric, alert.startedAt, alert.resolvedAt, latestAt])

  const { threshold, min, max } = alert.condition
  const label = describeCondition(alert.condition, definition)
  const thresholds: Threshold[] = [threshold, min, max].filter((v) => v != null).map((value) => ({ value, label }))

  if (forgotten) return <p className="text-sm text-muted">Its Device was forgotten, and its Readings with it.</p>
  if (failed) return <p className="text-sm text-fire">Couldn’t load the history.</p>
  if (!loaded) return <div className="h-36" />
  return (
    <HistoryChart
      history={loaded.history}
      from={loaded.from}
      to={loaded.to}
      kind={definition?.kind ?? (typeof alert.value === 'boolean' ? 'boolean' : 'numeric')}
      unit={definition?.unit ?? ''}
      intervalSeconds={sensorMetric?.intervalSeconds ?? 60}
      thresholds={thresholds}
      shaded={{
        start: Date.parse(alert.startedAt),
        end: loaded.end,
        label: `The Alert, shaded, from ${formatTime(alert.startedAt)} to ${alert.resolvedAt ? formatTime(alert.resolvedAt) : 'now'}`,
      }}
    />
  )
}
