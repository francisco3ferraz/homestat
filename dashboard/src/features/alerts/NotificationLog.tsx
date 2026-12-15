import { useEffect, useId, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { api, type Notification, type NotificationStatus } from '../../api/client'
import { field } from '../../components/fields'
import { useHomeData } from '../../home/context'
import { formatTime } from '../../lib/time'
import { alertPath } from './alert'
import { alertSubjects, notificationStatuses } from './notification'
import { describeRule } from './rules'

/** Which Notifications to list: one Person's, those with one status, both, or (with neither) the latest. */
type Filter = { personId?: string; status?: NotificationStatus }

type FilteredNotifications = { key: string; notifications?: Notification[]; failed?: boolean }

/**
 * The latest Notifications, kept live by the event stream, or those matching a filter, which the backend is asked for
 * so older ones are found too. Any change to the latest asks again. Undefined while loading, null if it failed.
 */
function useNotifications({ personId, status }: Filter): Notification[] | null | undefined {
  const { notifications } = useHomeData()
  // The backend's answer for the filter it was asked about, so a change of filter never shows the last one's rows.
  const [answer, setAnswer] = useState<FilteredNotifications>()
  const filtering = personId !== undefined || status !== undefined
  const key = JSON.stringify([personId, status])

  useEffect(() => {
    if (!filtering) return
    let stale = false
    api
      .GET('/api/notifications', { params: { query: { personId, status } } })
      .then(({ data }) => !stale && setAnswer(data ? { key, notifications: data } : { key, failed: true }))
      .catch(() => !stale && setAnswer({ key, failed: true }))
    return () => {
      stale = true
    }
  }, [filtering, key, personId, status, notifications])

  if (!filtering) return notifications
  if (answer?.key !== key) return undefined
  return answer.failed ? null : answer.notifications
}

// A status the URL names that isn't one filters nothing.
function statusIn(value: string | null): NotificationStatus | undefined {
  return Object.keys(notificationStatuses).find((s): s is NotificationStatus => s === value)
}

/** Every Notification, newest first, filtered by Person and status as the URL says. */
export default function NotificationLog() {
  const { persons } = useHomeData()
  const [params, setParams] = useSearchParams()
  const id = useId()
  const personId = params.get('person') || undefined
  const status = statusIn(params.get('status'))
  const shown = useNotifications({ personId, status })

  function filter(name: 'person' | 'status', value: string) {
    setParams((current) => {
      const next = new URLSearchParams(current)
      if (value) next.set(name, value)
      else next.delete(name)
      return next
    })
  }

  return (
    <>
      <div className="mb-4 flex flex-wrap items-center gap-x-5 gap-y-2 text-sm">
        <span className="flex items-center gap-2">
          <label htmlFor={`${id}-person`} className="text-muted">
            Person
          </label>
          <select id={`${id}-person`} value={personId ?? ''} onChange={(e) => filter('person', e.target.value)} className={field}>
            <option value="">Everyone</option>
            {persons?.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
        </span>
        <span className="flex items-center gap-2">
          <label htmlFor={`${id}-status`} className="text-muted">
            Status
          </label>
          <select id={`${id}-status`} value={status ?? ''} onChange={(e) => filter('status', e.target.value)} className={field}>
            <option value="">Any</option>
            {Object.entries(notificationStatuses).map(([value, { word }]) => (
              <option key={value} value={value}>
                {word}
              </option>
            ))}
          </select>
        </span>
      </div>
      <section aria-label="Notification log" className="overflow-hidden rounded-2xl border border-line">
        {shown === null ? (
          <p role="alert" className="px-5 py-4 text-sm text-fire">
            Couldn’t load the matching Notifications.
          </p>
        ) : shown === undefined ? (
          <p className="px-5 py-4 text-sm text-muted">Loading…</p>
        ) : shown.length === 0 ? (
          <p className="px-5 py-4 text-sm text-muted">{personId || status ? 'No Notifications match.' : 'No Notifications yet.'}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="text-left text-xs text-muted">
                <tr>
                  <th className="px-5 py-2 font-normal">Queued</th>
                  <th className="px-5 py-2 font-normal">To</th>
                  <th className="px-5 py-2 font-normal">About</th>
                  <th className="px-5 py-2 font-normal">Status</th>
                </tr>
              </thead>
              <tbody>
                {shown.map((n) => (
                  <NotificationRow key={n.id} notification={n} />
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  )
}

function NotificationRow({ notification: n }: { notification: Notification }) {
  const status = notificationStatuses[n.status]
  return (
    <tr className="border-t border-line align-middle">
      <td className="px-5 py-2.5 whitespace-nowrap text-muted">{formatTime(n.queuedAt)}</td>
      <td className="px-5 py-2.5">{n.personName}</td>
      <td className="px-5 py-2.5">
        <About notification={n} />
      </td>
      <td className="px-5 py-2.5">
        <span className={status.className}>{status.word}</span>
        {n.status === 'retrying' && (
          <span className="text-xs text-muted">
            {' '}
            · attempt {n.attempts}
            {n.nextAttemptAt && `, next ${formatTime(n.nextAttemptAt)}`}
          </span>
        )}
        {n.lastError && n.status !== 'sent' && <div className="text-xs text-muted">{n.lastError}</div>}
      </td>
    </tr>
  )
}

// A Notification about an Alert links to it; the rest (a test, a Device gone offline or back) are the system's own.
function About({ notification: n }: { notification: Notification }) {
  const { alerts, rooms, metrics } = useHomeData()
  if (n.alertId === null)
    return (
      <>
        <span className="text-muted">System · </span>
        {n.text}
      </>
    )
  // An Alert older than the log isn't in the home, so it goes by its Notification's own words.
  const alert = alerts?.find((a) => a.id === n.alertId)
  const room = alert && rooms?.find((r) => r.id === alert.roomId)
  const subject = alertSubjects[n.subject] ?? n.subject
  return (
    <Link to={alertPath(n.alertId)} className="underline decoration-line underline-offset-4 hover:decoration-ink">
      {alert ? `${subject}: ${describeRule(alert, metrics)}${room ? ` in ${room.name}` : ''}` : `${subject}: ${n.text}`}
    </Link>
  )
}
