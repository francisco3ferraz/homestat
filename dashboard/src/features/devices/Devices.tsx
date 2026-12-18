import { useId, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import type { Device, Room } from '../../api/client'
import { deviceName, devicePath } from './device'
import { useHomeData } from '../../home/context'
import { Highlight } from '../../components/Highlight'
import PageHeading from '../../components/PageHeading'
import OnlineStatus from './OnlineStatus'
import { OutdatedSign, UpdateButton } from './Outdated'
import RoomPicker from './RoomPicker'

type Filter = { value: string; label: string; keeps: (device: Device) => boolean }

function filtersFor(rooms: Room[]): Filter[] {
  return [
    { value: 'all', label: 'All', keeps: () => true },
    { value: 'unassigned', label: 'Unassigned', keeps: (d) => d.roomId === null },
    { value: 'offline', label: 'Offline', keeps: (d) => !d.online },
    ...rooms.map((room) => ({ value: room.id, label: room.name, keeps: (d: Device) => d.roomId === room.id })),
  ]
}

function byName(a: Device, b: Device) {
  return deviceName(a).toLowerCase().localeCompare(deviceName(b).toLowerCase())
}

export default function Devices() {
  const { devices, rooms, error } = useHomeData()
  const [params] = useSearchParams()

  if (devices === undefined || rooms === undefined) return !error && <p className="text-sm text-muted">Loading…</p>

  const filters = filtersFor(rooms)
  // A filter for a Room that has since been deleted shows every Device.
  const filter = filters.find((f) => f.value === params.get('filter')) ?? filters[0]
  const shown = devices.filter(filter.keeps)
  const unassigned = shown.filter((d) => d.roomId === null).sort(byName)
  const roomOrder = (d: Device) => rooms.findIndex((r) => r.id === d.roomId)
  const placed = shown.filter((d) => d.roomId !== null).sort((a, b) => roomOrder(a) - roomOrder(b) || byName(a, b))

  return (
    <>
      <PageHeading title="Devices" />
      <nav aria-label="Filter Devices" data-highlight-root className="relative mb-6 flex flex-wrap gap-1">
        {filters.map(({ value, label }) => {
          const active = value === filter.value
          return (
            <Link
              key={value}
              to={{ search: `?filter=${encodeURIComponent(value)}` }}
              aria-current={active ? 'true' : undefined}
              className={`relative rounded-lg px-3 py-1 text-sm ${active ? 'font-medium text-ink' : 'text-muted hover:text-ink'}`}
            >
              {active && <Highlight group="device-filter" className="rounded-lg bg-raised shadow-sm ring-1 ring-line" />}
              <span className="relative">{label}</span>
            </Link>
          )
        })}
      </nav>

      {devices.length === 0 ? (
        <p className="text-sm text-muted">No Devices yet. Power one on and it appears here as an Unassigned Device.</p>
      ) : shown.length === 0 ? (
        <p className="text-sm text-muted">No Devices match this filter.</p>
      ) : null}

      {unassigned.length > 0 && (
        <DeviceSection
          title="Unassigned Devices"
          count={unassigned.length}
          note="Their Readings are kept, but never notify anyone until placed in a Room."
          devices={unassigned}
        />
      )}
      {placed.length > 0 && <DeviceSection title="Placed Devices" count={placed.length} devices={placed} />}
    </>
  )
}

function DeviceSection({ title, count, note, devices }: { title: string; count: number; note?: ReactNode; devices: Device[] }) {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId} className="mb-6 rounded-2xl border border-line bg-card">
      <header className="flex flex-wrap items-baseline gap-x-2 gap-y-1 px-5 py-4">
        <h2 id={headingId} className="font-medium">
          {title}
        </h2>
        <span className="text-sm text-muted tabular-nums">{count}</span>
        {note && <p className="w-full text-sm text-muted">{note}</p>}
      </header>
      <ul>
        {devices.map((device) => (
          <DeviceRow key={device.id} device={device} />
        ))}
      </ul>
    </section>
  )
}

function DeviceRow({ device }: { device: Device }) {
  const { metrics, conflicts } = useHomeData()
  const name = deviceName(device)
  const conflicted = conflicts?.some((c) => c.deviceId === device.id) ?? false

  return (
    <li
      aria-label={name}
      className="grid gap-3 border-t border-line px-5 py-3 text-sm sm:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)_minmax(0,1fr)_minmax(0,1.5fr)] sm:items-center"
    >
      <div className="min-w-0">
        <Link to={devicePath(device.id)} className="font-medium hover:underline">
          {name}
        </Link>
        {device.name !== null && <div className="truncate font-mono text-xs text-muted">{device.id}</div>}
        {device.firmware !== null && (
          <div className="truncate text-xs text-muted">
            Firmware <span className="font-mono">{device.firmware}</span>
          </div>
        )}
        {device.outdated && (
          <div className="mt-1.5 flex flex-wrap items-center gap-2">
            <OutdatedSign device={device} />
            <UpdateButton device={device} />
          </div>
        )}
      </div>
      <div>
        <RoomPicker device={device} />
      </div>
      <div className="flex flex-col gap-1">
        <OnlineStatus device={device} />
        {conflicted && (
          <span className="inline-flex items-center gap-1.5 text-xs text-pend">
            <span aria-hidden className="size-1.5 rounded-full bg-pend" />
            Metric Conflict
          </span>
        )}
      </div>
      <div className="text-muted">
        {device.sensors.length === 0
          ? 'No Sensors announced'
          : device.sensors.map((sensor) => (
              <div key={sensor.key}>
                {sensor.key}{' '}
                <span className="text-muted/70">
                  ({sensor.metrics.map((m) => metrics?.find((definition) => definition.key === m.key)?.name ?? m.name).join(', ')})
                </span>
              </div>
            ))}
      </div>
    </li>
  )
}
