import { useState, type FormEvent } from 'react'
import type { Device, Reading, Room, SensorMetric } from './api/client'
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
    <li className="device" aria-label={name}>
      <div className="device-head">
        <h3>{name}</h3>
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
              <dl className="readings">
                {sensor.metrics.map((metric) => (
                  <div key={metric.key} title={describeTime(readings[metric.key])}>
                    <dt>{describeMetric(metric)}</dt>
                    <dd>{formatValue(readings[metric.key])}</dd>
                  </div>
                ))}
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

function describeMetric(metric: SensorMetric) {
  return metric.kind === 'numeric' ? `${metric.name} (${metric.unit})` : `${metric.name} (yes/no)`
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
