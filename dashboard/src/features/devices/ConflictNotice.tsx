import { useId } from 'react'
import type { Device, MetricConflict } from '../../api/client'
import { deviceName } from './device'
import { button } from '../../components/buttons'
import { useHomeData } from '../../home/context'
import { timeAgo, useNow } from '../../lib/time'
import { describeUnit } from '../../lib/units'

/** A Metric Conflict on the Device, explained, with the two ways to resolve it. */
export default function ConflictNotice({ device, conflict }: { device: Device; conflict: MetricConflict }) {
  const headingId = useId()
  const { metrics, resolveConflict } = useHomeData()
  const now = useNow()
  const metric = metrics?.find((m) => m.key === conflict.metric)
  if (!metric) return null

  const name = deviceName(device)
  const announced = describeUnit(conflict.unit, conflict.kind)
  const defined = describeUnit(metric.unit, metric.kind)
  const raisedAt = new Date(conflict.raisedAt).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })

  function adopt() {
    if (
      confirm(`Change ${metric!.name} to ${announced} for the whole home? Devices that announce it in ${defined} will be held instead.`)
    ) {
      resolveConflict(conflict.deviceId, conflict.metric, 'adopt')
    }
  }

  return (
    <section aria-labelledby={headingId} className="mb-6 rounded-2xl border border-l-4 border-line border-l-pend p-5">
      <h2 id={headingId} className="font-medium text-pend">
        Metric Conflict: {metric.name}
      </h2>
      <p className="mt-1 text-sm">
        {name} announces {metric.name} in <strong className="font-medium">{announced}</strong>, but the Metric is in{' '}
        <strong className="font-medium">{defined}</strong>. Its {metric.name} Readings are held since {raisedAt} (
        {timeAgo(conflict.raisedAt, now)}): not charted, and not checked by any Alert Rule.
      </p>
      {conflict.kind === metric.kind ? (
        <div className="mt-4 flex flex-wrap gap-2">
          <button type="button" className={button} onClick={() => resolveConflict(conflict.deviceId, conflict.metric, 'keep')}>
            Keep {defined}: {announced} means the same
          </button>
          <button type="button" className={button} onClick={adopt}>
            Change {metric.name} to {announced}
          </button>
        </div>
      ) : (
        <p className="mt-2 text-sm text-muted">
          A Metric never changes between a number and yes/no. This stays held until the Device announces {metric.name} as {defined} again,
          or reports it under a new Metric key.
        </p>
      )}
    </section>
  )
}
