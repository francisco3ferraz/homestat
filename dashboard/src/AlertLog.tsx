import type { Alert, Device, Metric, Notification, NotificationSubject, Room } from './api/client'
import { isStale, staleHint } from './homeState'
import { describeRule, formatAlertValue } from './rules'

type Props = {
  alerts: Alert[]
  devices: Device[]
  rooms: Room[]
  metrics: Metric[]
  /** The latest Notifications, kept live by the event stream. */
  notifications: Notification[]
  /** Lists every Notification about the Alert in the Notification log, older ones included. */
  onShowNotifications: (alertId: string) => void
}

const subjects: Record<NotificationSubject, string> = {
  test: 'test',
  'alert-fired': 'fired',
  'alert-resolved': 'resolved',
  'alert-reminder': 'reminder',
  'device-offline': 'Device offline',
  'device-online': 'Device back online',
}

const endings: Record<NonNullable<Alert['resolveReason']>, string> = {
  cleared: '',
  'device-moved': 'Device moved',
  'device-forgotten': 'Device forgotten',
  'rule-edited': 'rule edited',
  'rule-deleted': 'rule deleted',
  'rule-disabled': 'rule disabled',
  'no-longer-applies': 'rule no longer applies',
}

export default function AlertLog({ alerts, devices, rooms, metrics, notifications, onShowNotifications }: Props) {
  const logged = alerts.filter((a) => a.status !== 'pending')

  return (
    <section aria-labelledby="alert-log-heading">
      <h1 id="alert-log-heading">Alert log</h1>
      {logged.length === 0 ? (
        <p className="hint">No Alerts have fired yet.</p>
      ) : (
        <div className="table-scroll">
          <table className="log">
            <thead>
              <tr>
                <th>Status</th>
                <th>Fired</th>
                <th>Resolved</th>
                <th>Room</th>
                <th>Device</th>
                <th>Rule</th>
                <th>Value</th>
                <th>Notified</th>
              </tr>
            </thead>
            <tbody>
              {logged.map((alert) => {
                const device = devices.find((d) => d.id === alert.deviceId)
                const reason = alert.resolveReason ? endings[alert.resolveReason] : ''
                const stale = isStale(alert, devices)
                return (
                  <tr key={alert.id} className={stale ? `${alert.status} stale` : alert.status}>
                    <td title={stale ? staleHint : undefined}>
                      {alert.status === 'firing' ? (stale ? 'Firing (stale)' : 'Firing') : 'Resolved'}
                    </td>
                    <td>{formatTime(alert.firedAt)}</td>
                    <td>
                      {formatTime(alert.resolvedAt)}
                      {reason && <span className="meta"> ({reason})</span>}
                    </td>
                    <td>{describeRoom(alert.roomId, rooms)}</td>
                    <td>{device?.name ?? alert.deviceId}</td>
                    <td>{describeRule(alert, metrics)}</td>
                    <td>{formatAlertValue(alert, metrics)}</td>
                    <td>
                      {alert.roomId === null ? (
                        <span className="meta">Nobody: an Unassigned Device</span>
                      ) : (
                        <>
                          <ul className="notified" aria-label="Notifications">
                            {notifications
                              .filter((n) => n.alertId === alert.id)
                              .reverse()
                              .map((n) => (
                                <li key={n.id} className={n.status}>
                                  {n.personName}: {subjects[n.subject]}, {n.status}
                                </li>
                              ))}
                          </ul>
                          <button type="button" className="link" onClick={() => onShowNotifications(alert.id)}>
                            All Notifications
                          </button>
                        </>
                      )}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

function describeRoom(roomId: string | null, rooms: Room[]) {
  if (roomId === null) return 'Unassigned'
  return rooms.find((r) => r.id === roomId)?.name ?? 'a deleted Room'
}

function formatTime(time: string | null) {
  return time === null ? '–' : new Date(time).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' })
}
