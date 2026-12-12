import { useState, type FormEvent } from 'react'
import type { Device, Metric, Reading, Room, SensorMetric } from './api/client'
import { isHeld, isStale, openAlerts, staleHint } from './homeState'
import { describeRule, formatAlertValue } from './rules'
import { describeUnit } from './units'
import type { Home } from './useHome'

type Props = {
  device: Device
  rooms: Room[]
  home: Home
}

export default function DeviceCard({ device, rooms, home }: Props) {
  const [renaming, setRenaming] = useState(false)
  const name = device.name ?? device.id
  const readings = home.readings[device.id] ?? {}
  const alerts = openAlerts(home.alerts, device.id)
  const firing = alerts.some((a) => a.status === 'firing')

  async function rename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const newName = new FormData(event.currentTarget).get('name') as string
    if (await home.renameDevice(device.id, newName)) setRenaming(false)
  }

  function forget() {
    if (confirm(`Forget ${name}? It disappears from the dashboard, and comes back as an Unassigned Device if it connects again.`)) {
      home.forgetDevice(device.id)
    }
  }

  return (
    <li className={firing ? 'device alerting' : 'device'} aria-label={name}>
      <div className="device-head">
        <h3>{name}</h3>
        <span className={device.online ? 'badge online' : 'badge offline'}>{device.online ? 'Online' : 'Offline'}</span>
      </div>
      <p className="meta">
        <code>{device.id}</code> · last seen {formatLastSeen(device.lastSeenAt)}
      </p>
      {alerts.length > 0 && (
        <ul className="alerts" aria-label="Alerts">
          {alerts.map((alert) => {
            const stale = isStale(alert, [device])
            return (
              <li key={alert.id} className={stale ? `${alert.status} stale` : alert.status} title={stale ? staleHint : undefined}>
                <strong>{alert.status === 'pending' ? 'Pending' : stale ? 'Firing (stale)' : 'Firing'}:</strong>{' '}
                {describeRule(alert, home.metrics)} ({formatAlertValue(alert, home.metrics)})
              </li>
            )
          })}
        </ul>
      )}
      {device.sensors.length === 0 ? (
        <p className="meta">No Sensors announced.</p>
      ) : (
        <ul className="sensors">
          {device.sensors.map((sensor) => (
            <li key={sensor.key}>
              <span className="sensor-key">{sensor.key}</span>
              <dl className="readings">
                {sensor.metrics.map((metric) => {
                  const held = isHeld(home.conflicts, device.id, metric.key)
                  const definition = home.metrics?.find((m) => m.key === metric.key)
                  return (
                    <div
                      key={metric.key}
                      title={held ? 'Held until its Metric Conflict is resolved' : describeTime(readings[metric.key])}
                    >
                      <dt>{describeMetric(metric, definition, held)}</dt>
                      <dd className={held ? 'held' : undefined}>{held ? 'Held' : formatValue(readings[metric.key])}</dd>
                    </div>
                  )
                })}
              </dl>
            </li>
          ))}
        </ul>
      )}
      <div className="controls">
        <label>
          Room{' '}
          <select value={device.roomId ?? ''} onChange={(e) => home.placeDevice(device.id, e.target.value || null)}>
            <option value="">Unassigned</option>
            {rooms.map((room) => (
              <option key={room.id} value={room.id}>
                {room.name}
              </option>
            ))}
          </select>
        </label>
        {renaming ? (
          <form className="inline-form" onSubmit={rename}>
            <input name="name" aria-label="Device name" defaultValue={device.name ?? ''} placeholder="Name it announces" autoFocus />
            <button type="submit">Save</button>
            <button type="button" onClick={() => setRenaming(false)}>
              Cancel
            </button>
          </form>
        ) : (
          <>
            <button type="button" onClick={() => setRenaming(true)}>
              Rename
            </button>
            <button type="button" onClick={forget}>
              Forget
            </button>
          </>
        )}
      </div>
    </li>
  )
}

// A held Metric shows the unit the Device announces, since that is what its Readings are in.
function describeMetric(metric: SensorMetric, definition: Metric | undefined, held: boolean) {
  const name = definition?.name ?? metric.name
  const unit = held || !definition ? describeUnit(metric.unit, metric.kind) : describeUnit(definition.unit, definition.kind)
  return `${name} (${unit})`
}

function formatValue(reading: Reading | undefined) {
  if (reading === undefined) return 'No Readings yet'
  if (typeof reading.value === 'boolean') return reading.value ? 'Yes' : 'No'
  return reading.value.toLocaleString(undefined, { maximumFractionDigits: 2 })
}

function describeTime(reading: Reading | undefined) {
  return reading && `Taken ${new Date(reading.time).toLocaleString()}, received ${new Date(reading.receivedAt).toLocaleString()}`
}

function formatLastSeen(lastSeenAt: string | null) {
  return lastSeenAt === null ? 'never' : new Date(lastSeenAt).toLocaleString()
}
