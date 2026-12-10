import type { Device, SensorMetric } from './api/client'
import { useDevices } from './useDevices'

export default function UnassignedDevices() {
  const { devices, error } = useDevices()

  return (
    <section aria-labelledby="unassigned-heading">
      <h1 id="unassigned-heading">Unassigned Devices</h1>
      <p className="hint">Devices that have announced themselves but aren't placed in a Room yet.</p>
      {error && <p role="alert" className="error">{error}</p>}
      {devices === undefined && !error && <p>Loading…</p>}
      {devices?.length === 0 && <p>No Devices yet. Power one on and it will show up here.</p>}
      {devices && devices.length > 0 && (
        <ul className="devices">
          {devices.map((device) => (
            <DeviceCard key={device.id} device={device} />
          ))}
        </ul>
      )}
    </section>
  )
}

function DeviceCard({ device }: { device: Device }) {
  return (
    <li className="device" aria-label={device.name ?? device.id}>
      <div className="device-head">
        <h2>{device.name ?? device.id}</h2>
        <span className={device.online ? 'badge online' : 'badge offline'}>{device.online ? 'Online' : 'Offline'}</span>
      </div>
      <p className="meta">
        <code>{device.id}</code> · last seen {formatLastSeen(device.lastSeenAt)}
      </p>
      {device.sensors.length === 0 ? (
        <p className="meta">No Sensors announced.</p>
      ) : (
        <ul className="sensors">
          {device.sensors.map((sensor) => (
            <li key={sensor.key}>
              <span className="sensor-key">{sensor.key}</span>
              <span className="metrics">{sensor.metrics.map(describeMetric).join(', ')}</span>
            </li>
          ))}
        </ul>
      )}
    </li>
  )
}

function describeMetric(metric: SensorMetric) {
  return metric.kind === 'numeric' ? `${metric.name} (${metric.unit})` : `${metric.name} (yes/no)`
}

function formatLastSeen(lastSeenAt: string | null) {
  return lastSeenAt === null ? 'never' : new Date(lastSeenAt).toLocaleString()
}
