import { useId, useLayoutEffect, useRef } from 'react'
import { Link } from 'react-router'
import type { Device, Reading, Room } from '../api/client'
import { LastSeen, OnlineDot } from '../devices/OnlineStatus'
import { deviceName, devicePath, isHeld, isStale, openAlerts, staleHint } from '../homeState'
import { useHomeData } from '../shell/homeContext'
import { ease, reducedMotion } from '../shell/motion'
import { formatValue } from '../units'

/**
 * A Room and the Device in it. The card is designed for one Device per Room, but the home may hold more, so any
 * extra Device is listed beneath the first rather than hidden. Every value shown is one Device's own Reading.
 */
export default function RoomCard({ room }: { room: Room }) {
  const headingId = useId()
  const { devices, alerts } = useHomeData()
  const [device, ...extra] = (devices ?? [])
    .filter((d) => d.roomId === room.id)
    .sort((a, b) => deviceName(a).toLowerCase().localeCompare(deviceName(b).toLowerCase()))
  const open = (alerts ?? []).filter((a) => a.roomId === room.id && a.status !== 'resolved')
  const firing = open.filter((a) => a.status === 'firing')
  const pending = open.some((a) => a.status === 'pending')
  const stale = firing.length > 0 && firing.every((a) => isStale(a, devices))

  return (
    <section
      aria-labelledby={headingId}
      className={`flex flex-col rounded-2xl border bg-card p-5 ${firing.length > 0 ? 'border-fire/50' : 'border-line'}`}
    >
      <header className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id={headingId} className="font-medium">
            {room.name}
          </h2>
          {device && <DeviceLink device={device} />}
        </div>
        <div className="flex shrink-0 gap-3 text-xs">
          {firing.length > 0 && (
            <span className="inline-flex items-center gap-1.5 font-medium text-fire" title={stale ? staleHint : undefined}>
              <span aria-hidden className="size-1.5 animate-pulse rounded-full bg-fire" />
              {stale ? 'Firing · stale' : 'Firing'}
            </span>
          )}
          {pending && (
            <span className="inline-flex items-center gap-1.5 font-medium text-pend">
              <span aria-hidden className="size-1.5 rounded-full bg-pend" />
              Pending
            </span>
          )}
        </div>
      </header>
      {device ? (
        <>
          <DeviceReadings device={device} />
          {extra.map((other) => (
            <div key={other.id} className="mt-5 border-t border-line pt-4">
              <DeviceLink device={other} />
              <DeviceReadings device={other} />
            </div>
          ))}
        </>
      ) : (
        <div className="mt-6 flex flex-1 items-end justify-between gap-2 text-sm">
          <p className="text-muted">No Device here yet.</p>
          <Link to="/devices?filter=unassigned" className="underline decoration-line underline-offset-4 hover:decoration-ink">
            Place one
          </Link>
        </div>
      )}
    </section>
  )
}

function DeviceLink({ device }: { device: Device }) {
  return (
    <Link to={devicePath(device.id)} className="mt-0.5 flex items-center gap-1.5 text-xs text-muted hover:text-ink">
      <OnlineDot online={device.online} />
      <span className="truncate">{deviceName(device)}</span>
      {!device.online && (
        <span className="shrink-0">
          · <LastSeen device={device} />
        </span>
      )}
    </Link>
  )
}

const tones = {
  ok: '',
  stale: 'text-muted',
  firing: 'font-medium text-fire',
  pending: 'font-medium text-pend',
  held: 'text-muted',
}

function DeviceReadings({ device }: { device: Device }) {
  const { readings, metrics, conflicts, alerts } = useHomeData()
  const latest = readings[device.id] ?? {}
  const open = openAlerts(alerts, device.id)
  const reported = device.sensors.flatMap((s) => s.metrics).filter((metric, i, all) => all.findIndex((m) => m.key === metric.key) === i)

  if (reported.length === 0) return <p className="mt-6 text-sm text-muted">No Sensors announced.</p>

  return (
    <dl className="mt-6 grid grid-cols-[repeat(auto-fill,minmax(6rem,1fr))] gap-4">
      {reported.map((metric) => {
        const held = isHeld(conflicts, device.id, metric.key)
        const alert = open.find((a) => a.metric === metric.key && a.status === 'firing') ?? open.find((a) => a.metric === metric.key)
        // An offline Device's Readings are stale, even the one behind an Alert: the Room's label still says Firing.
        const tone = held ? 'held' : !device.online ? 'stale' : alert ? alert.status : 'ok'
        const definition = metrics?.find((m) => m.key === metric.key)
        // A held Metric's Readings are in the unit the Device announces, not the Metric's.
        const unit = held || !definition ? metric.unit : definition.unit
        return (
          <div key={metric.key} title={held ? 'Held until its Metric Conflict is resolved' : undefined}>
            <dt className="text-xs text-muted">{definition?.name ?? metric.name}</dt>
            <dd className={`mt-0.5 text-xl tracking-tight tabular-nums ${tones[tone]}`}>
              <ReadingValue reading={latest[metric.key]} unit={unit} held={held} />
            </dd>
          </div>
        )
      })}
    </dl>
  )
}

/** The latest Reading's value, which flashes softly in place when a new Reading arrives. */
function ReadingValue({ reading, unit, held }: { reading: Reading | undefined; unit: string | null; held: boolean }) {
  const ref = useRef<HTMLSpanElement>(null)
  const receivedAt = reading?.receivedAt
  const shown = useRef(receivedAt)

  useLayoutEffect(() => {
    if (shown.current === receivedAt) return
    shown.current = receivedAt
    if (!reducedMotion()) ref.current?.animate([{ opacity: 0.3 }, { opacity: 1 }], { duration: 350, easing: ease })
  }, [receivedAt])

  const text = reading === undefined ? '—' : formatValue(reading.value, unit)
  return (
    <span ref={ref}>
      {held ? (
        <>
          <s>{text}</s>
          <span className="sr-only"> (held)</span>
        </>
      ) : (
        text
      )}
    </span>
  )
}
