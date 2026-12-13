import { useId, type ReactNode } from 'react'
import { Link } from 'react-router'
import type { AlertRule, Device, Room } from '../api/client'
import { alertPath } from '../homeState'
import { describeResolveReason, describeRule, formatAlertValue, roomRuleCovers, rulesCovering } from '../rules'
import { useHomeData } from '../shell/homeContext'
import { describeUnit } from '../units'
import AlertStatus from './AlertStatus'

function Panel({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId} className="overflow-hidden rounded-2xl border border-line">
      <header className="flex items-baseline justify-between gap-3 border-b border-line px-5 py-3">
        <h2 id={headingId} className="font-medium">
          {title}
        </h2>
        {action}
      </header>
      {children}
    </section>
  )
}

/** The Device's Sensors and the Metrics each reports. */
export function Sensors({ device }: { device: Device }) {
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

// What each rule covers, as the Admin set it up: the Device itself, or the Rooms of a Room Rule. An enabled Device Rule
// says when it replaces Room Rules covering the Device's Room, since those are then left out of the list.
function describeCoverage(rule: AlertRule, device: Device, rules: AlertRule[] | undefined, rooms: Room[] | undefined) {
  if (rule.deviceId !== null) {
    const roomId = device.roomId
    const replaces = rule.enabled && roomId !== null && (rules ?? []).some((r) => r.metric === rule.metric && roomRuleCovers(r, roomId))
    return replaces ? 'Device Rule, replaces the Room Rules on its Metric' : 'Device Rule'
  }
  if (rule.allRooms) return 'Room Rule, all Rooms'
  const names = rule.roomIds.map((id) => rooms?.find((r) => r.id === id)?.name).filter((name) => name !== undefined)
  return names.length > 0 ? `Room Rule, in ${names.join(', ')}` : 'Room Rule, chosen Rooms'
}

/** The Alert Rules covering this Device. A Device Rule replaces the Room Rules on its Metric, so those are left out. */
export function CoveringRules({ device }: { device: Device }) {
  const { rules, rooms, metrics } = useHomeData()
  const covering = rulesCovering(rules, device)

  return (
    <Panel
      title="Alert Rules covering this Device"
      action={
        <Link to="/alerts?tab=rules" className="text-sm text-muted hover:text-ink">
          Manage
        </Link>
      }
    >
      {covering.length === 0 ? (
        <p className="px-5 py-4 text-sm text-muted">
          {device.roomId === null
            ? 'None. No Room Rule covers an Unassigned Device; place it in a Room, or add a Device Rule.'
            : 'None. No Alert Rule covers this Device.'}
        </p>
      ) : (
        <ul className="divide-y divide-line text-sm">
          {covering.map((rule) => {
            const name = describeRule(rule, metrics)
            return (
              <li key={rule.id} aria-label={name} className="flex flex-wrap justify-between gap-x-4 gap-y-1 px-5 py-2.5">
                <span className={rule.enabled ? 'font-medium' : 'text-muted line-through'}>{name}</span>
                <span className="text-muted">
                  {describeCoverage(rule, device, rules, rooms)}
                  {!rule.enabled && ' · disabled'}
                </span>
              </li>
            )
          })}
        </ul>
      )}
    </Panel>
  )
}

const formatTime = (time: string) => new Date(time).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })

/** The Device's Alerts, newest first, each opening its own page. */
export function AlertHistory({ device }: { device: Device }) {
  const { alerts, metrics } = useHomeData()
  const own = (alerts ?? []).filter((a) => a.deviceId === device.id)

  return (
    <Panel title="Alert history">
      {own.length === 0 ? (
        <p className="px-5 py-4 text-sm text-muted">No Alerts on this Device.</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-xs text-muted">
              <tr>
                <th className="px-5 py-2 font-normal">Status</th>
                <th className="px-5 py-2 font-normal">Rule</th>
                <th className="px-5 py-2 font-normal">Value</th>
                <th className="px-5 py-2 font-normal">Fired</th>
                <th className="px-5 py-2 font-normal">Resolved</th>
              </tr>
            </thead>
            <tbody>
              {own.map((alert) => (
                <tr key={alert.id} className="border-t border-line hover:bg-sunk/60">
                  <td className="px-5 py-2.5">
                    <AlertStatus status={alert.status} />
                  </td>
                  <td className="px-5 py-2.5">
                    <Link to={alertPath(alert.id)} className="font-medium hover:underline">
                      {describeRule(alert, metrics)}
                    </Link>
                  </td>
                  <td className="px-5 py-2.5 tabular-nums">{formatAlertValue(alert, metrics)}</td>
                  <td className="px-5 py-2.5 whitespace-nowrap text-muted">
                    {alert.firedAt ? formatTime(alert.firedAt) : `holding since ${formatTime(alert.startedAt)}`}
                  </td>
                  <td className="px-5 py-2.5 text-muted">
                    {alert.resolvedAt && (
                      <>
                        <span className="whitespace-nowrap">{formatTime(alert.resolvedAt)}</span>
                        <div className="text-xs">{describeResolveReason(alert)}</div>
                      </>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  )
}
