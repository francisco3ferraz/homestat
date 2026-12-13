import { useId, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import type { Device } from '../api/client'
import { alertPath, deviceName, openAlerts } from '../homeState'
import { describeRule, formatAlertValue } from '../rules'
import { button, dangerButton } from '../shell/buttons'
import { useHomeData } from '../shell/homeContext'
import PageHeading from '../shell/PageHeading'
import { timeAgo, useNow } from '../time'
import AlertStatus from './AlertStatus'
import ConflictNotice from './ConflictNotice'
import { OnlineDot } from './OnlineStatus'
import RoomPicker from './RoomPicker'

/** Everything about one Device: its status, what needs deciding about it, and what it reports. */
export default function DeviceDetail() {
  const { id } = useParams()
  const { devices, conflicts, error } = useHomeData()

  if (devices === undefined) return !error && <p className="text-sm text-muted">Loading…</p>
  const device = devices.find((d) => d.id === id)
  if (!device) return <PageHeading title="Device not found" />

  return (
    <>
      <DeviceHeading device={device} />
      {conflicts
        ?.filter((c) => c.deviceId === device.id)
        .map((conflict) => (
          <ConflictNotice key={conflict.metric} device={device} conflict={conflict} />
        ))}
      <OpenAlerts device={device} />
    </>
  )
}

function DeviceHeading({ device }: { device: Device }) {
  const { renameDevice, forgetDevice } = useHomeData()
  const navigate = useNavigate()
  const now = useNow()
  const [renaming, setRenaming] = useState(false)
  const name = deviceName(device)

  async function rename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (await renameDevice(device.id, new FormData(event.currentTarget).get('name') as string)) setRenaming(false)
  }

  async function forget() {
    if (!confirm(`Forget ${name}? It disappears from the dashboard, and comes back as an Unassigned Device if it connects again.`)) return
    if (await forgetDevice(device.id)) navigate('/devices')
  }

  return (
    <div className="mb-8 flex flex-wrap items-start justify-between gap-4">
      <div className="min-w-0">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
          <h1 className="text-2xl font-semibold tracking-tight">{name}</h1>
          <span className="inline-flex items-center gap-1.5 text-xs text-muted">
            <OnlineDot online={device.online} />
            <span aria-hidden>{device.online ? 'Online' : 'Offline'}</span>
          </span>
        </div>
        <p className="mt-1 text-xs text-muted">
          <span className="font-mono">{device.id}</span> ·{' '}
          {device.lastSeenAt === null ? 'never reported' : `last reported ${timeAgo(device.lastSeenAt, now)}`}
        </p>
      </div>
      {renaming ? (
        <form aria-label="Rename Device" className="flex flex-wrap items-center gap-2" onSubmit={rename}>
          <input
            name="name"
            aria-label="Device name"
            defaultValue={device.name ?? ''}
            placeholder="Name it announces"
            autoFocus
            className="rounded-lg border border-line bg-card px-2 py-1 text-sm"
          />
          <button type="submit" className={button}>
            Save
          </button>
          <button type="button" className={button} onClick={() => setRenaming(false)}>
            Cancel
          </button>
        </form>
      ) : (
        <div className="flex flex-wrap items-center gap-2">
          <div className="w-44">
            <RoomPicker device={device} />
          </div>
          <button type="button" className={button} onClick={() => setRenaming(true)}>
            Rename
          </button>
          <button type="button" className={dangerButton} onClick={forget}>
            Forget
          </button>
        </div>
      )}
    </div>
  )
}

// What is wrong on the Device now, before any detail. An offline Device's Alerts can't be trusted to be current.
function OpenAlerts({ device }: { device: Device }) {
  const headingId = useId()
  const { alerts, metrics } = useHomeData()
  const open = openAlerts(alerts, device.id)
  if (open.length === 0) return null

  return (
    <section aria-labelledby={headingId} className="mb-8">
      <h2 id={headingId} className="sr-only">
        Open Alerts
      </h2>
      <ul className="flex flex-col gap-2">
        {open.map((alert) => (
          <li key={alert.id}>
            <Link
              to={alertPath(alert.id)}
              className={`flex flex-wrap items-center gap-x-3 gap-y-1 rounded-2xl border border-l-4 border-line px-5 py-3 text-sm hover:bg-sunk/60 ${
                alert.status === 'firing' ? 'border-l-fire' : 'border-l-pend'
              }`}
            >
              <AlertStatus status={alert.status} />
              <span className="font-medium">{describeRule(alert, metrics)}</span>
              <span className="text-muted tabular-nums">{formatAlertValue(alert, metrics)}</span>
              {!device.online && <span className="text-muted italic">stale: the Device is offline</span>}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  )
}
