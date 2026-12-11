import type { Device, Metric, MetricConflict } from './api/client'
import { describeUnit } from './units'
import type { Home } from './useHome'

type Props = {
  conflicts: MetricConflict[]
  devices: Device[]
  metrics: Metric[]
  home: Home
}

export default function MetricConflicts({ conflicts, devices, metrics, home }: Props) {
  if (conflicts.length === 0) return null

  return (
    <section aria-labelledby="conflicts-heading" className="conflicts">
      <h1 id="conflicts-heading">Metric Conflicts</h1>
      <p className="hint">
        These Devices announce a Metric with a different unit or kind than the rest of the home. Their Readings for it are
        held, not shown, until you decide which is right.
      </p>
      <ul className="conflict-list">
        {conflicts.map((conflict) => {
          const device = devices.find((d) => d.id === conflict.deviceId)
          const metric = metrics.find((m) => m.key === conflict.metric)
          if (!device || !metric) return null
          return (
            <ConflictItem
              key={`${conflict.deviceId}/${conflict.metric}`}
              conflict={conflict}
              deviceName={device.name ?? device.id}
              metric={metric}
              home={home}
            />
          )
        })}
      </ul>
    </section>
  )
}

type ItemProps = {
  conflict: MetricConflict
  deviceName: string
  metric: Metric
  home: Home
}

function ConflictItem({ conflict, deviceName, metric, home }: ItemProps) {
  const announced = describeUnit(conflict.unit, conflict.kind)
  const defined = describeUnit(metric.unit, metric.kind)
  const sameKind = conflict.kind === metric.kind

  function adopt() {
    if (
      confirm(
        `Change ${metric.name} to ${announced} for the whole home? Devices that announce it in ${defined} will be held instead.`,
      )
    ) {
      home.resolveConflict(conflict.deviceId, conflict.metric, 'adopt')
    }
  }

  return (
    <li className="conflict" aria-label={`${deviceName}: ${metric.name}`}>
      <p>
        <strong>{deviceName}</strong> announces <strong>{metric.name}</strong> in <strong>{announced}</strong>, but the
        Metric is in <strong>{defined}</strong>.
      </p>
      {sameKind ? (
        <div className="controls">
          <button type="button" onClick={adopt}>
            Change {metric.name} to {announced}
          </button>
          <button type="button" onClick={() => home.resolveConflict(conflict.deviceId, conflict.metric, 'keep')}>
            Keep {defined}: {announced} means the same
          </button>
        </div>
      ) : (
        <p className="hint">
          A Metric never changes between a number and yes/no. This stays held until the Device announces {metric.name} as{' '}
          {defined} again, or reports it under a new Metric key.
        </p>
      )}
    </li>
  )
}
