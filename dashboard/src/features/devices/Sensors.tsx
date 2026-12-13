import type { Device } from '../../api/client'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import { describeUnit } from '../../lib/units'

/** The Device's Sensors and the Metrics each reports. */
export default function Sensors({ device }: { device: Device }) {
  const { metrics } = useHomeData()
  return (
    <Panel title="Sensors">
      {device.sensors.length === 0 ? (
        <p className="px-5 py-4 text-sm text-muted">No Sensors announced.</p>
      ) : (
        <ul className="divide-y divide-line text-sm">
          {device.sensors.map((sensor) => (
            <li key={sensor.key} aria-label={sensor.key} className="flex flex-wrap justify-between gap-x-4 gap-y-1 px-5 py-2.5">
              <span className="font-mono">{sensor.key}</span>
              <span className="text-muted">
                {sensor.metrics
                  .map((m) => {
                    const definition = metrics?.find((d) => d.key === m.key)
                    const unit = describeUnit(definition?.unit ?? m.unit, definition?.kind ?? m.kind)
                    return `${definition?.name ?? m.name}${unit ? ` (${unit})` : ''}`
                  })
                  .join(', ')}
              </span>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  )
}
