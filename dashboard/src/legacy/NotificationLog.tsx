import { useEffect, useState } from 'react'
import { api, type Notification, type NotificationStatus, type Person } from '../api/client'

type Props = {
  /** The latest Notifications, kept live by the event stream. */
  notifications: Notification[]
  persons: Person[]
  /** Only the Notifications about this Alert, when the Alert log asked for them. */
  alertId?: string
  onClearAlert: () => void
}

const statuses: { value: NotificationStatus; label: string }[] = [
  { value: 'queued', label: 'Queued' },
  { value: 'retrying', label: 'Retrying' },
  { value: 'sent', label: 'Sent' },
  { value: 'failed', label: 'Failed' },
]

export default function NotificationLog({ notifications, persons, alertId, onClearAlert }: Props) {
  const [personId, setPersonId] = useState('')
  const [status, setStatus] = useState<NotificationStatus | ''>('')
  // The backend's answer for the filter it was asked about, so a change of filter never shows the last one's rows.
  const [filtered, setFiltered] = useState<{ key: string; notifications?: Notification[]; error?: boolean }>()
  const filtering = personId !== '' || status !== '' || alertId !== undefined
  const key = `${personId}|${status}|${alertId ?? ''}`

  // A filter asks the backend, so it finds older Notifications too; any change to the latest asks again.
  useEffect(() => {
    if (!filtering) return
    let stale = false
    api
      .GET('/api/notifications', { params: { query: { personId: personId || undefined, status: status || undefined, alertId } } })
      .then(({ data }) => !stale && setFiltered(data ? { key, notifications: data } : { key, error: true }))
      .catch(() => !stale && setFiltered({ key, error: true }))
    return () => {
      stale = true
    }
  }, [filtering, key, personId, status, alertId, notifications])

  const current = filtered?.key === key ? filtered : undefined
  const shown = filtering ? current?.notifications : notifications
  const failed = notifications.filter((n) => n.status === 'failed').length

  return (
    <section aria-labelledby="notification-log-heading">
      <h1 id="notification-log-heading">Notification log</h1>
      {failed > 0 && (
        <p role="status" className="error">
          {failed === 1 ? '1 Notification' : `${failed} Notifications`} could not be delivered.
        </p>
      )}
      <div className="controls">
        <label>
          Person{' '}
          <select value={personId} onChange={(e) => setPersonId(e.target.value)}>
            <option value="">Everyone</option>
            {persons.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        </label>
        <label>
          Status{' '}
          <select value={status} onChange={(e) => setStatus(e.target.value as NotificationStatus | '')}>
            <option value="">Any</option>
            {statuses.map((s) => (
              <option key={s.value} value={s.value}>
                {s.label}
              </option>
            ))}
          </select>
        </label>
      </div>
      {alertId !== undefined && (
        <p className="hint">
          Showing the Notifications about one Alert.{' '}
          <button type="button" className="link" onClick={onClearAlert}>
            Show every Alert's
          </button>
        </p>
      )}
      {filtering && current?.error ? (
        <p role="alert" className="error">
          Couldn't load the matching Notifications.
        </p>
      ) : shown === undefined ? (
        <p>Loading…</p>
      ) : shown.length === 0 ? (
        <p className="hint">No Notifications{filtering ? ' match' : ' yet'}.</p>
      ) : (
        <div className="table-scroll">
          <table className="log">
            <thead>
              <tr>
                <th>Status</th>
                <th>Queued</th>
                <th>Person</th>
                <th>Text</th>
                <th>Delivery</th>
              </tr>
            </thead>
            <tbody>
              {shown.map((n) => (
                <tr key={n.id} className={n.status}>
                  <td>{statuses.find((s) => s.value === n.status)!.label}</td>
                  <td>{formatTime(n.queuedAt)}</td>
                  <td>{n.personName}</td>
                  <td>{n.text}</td>
                  <td>{describeDelivery(n)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

function describeDelivery(n: Notification) {
  const tries = `${n.attempts} ${n.attempts === 1 ? 'try' : 'tries'}`
  switch (n.status) {
    case 'queued':
      return 'Waiting to be sent'
    case 'retrying':
      return `${tries}; next at ${formatTime(n.nextAttemptAt)}. ${n.lastError ?? ''}`
    case 'sent':
      return `Sent ${formatTime(n.sentAt)}${n.attempts > 1 ? ` after ${tries}` : ''}`
    case 'failed':
      return n.attempts === 0 ? (n.lastError ?? 'Not sent') : `Gave up after ${tries}: ${n.lastError ?? 'unknown error'}`
  }
}

function formatTime(time: string | null) {
  return time === null ? '–' : new Date(time).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' })
}
