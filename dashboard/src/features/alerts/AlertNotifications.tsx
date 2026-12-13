import type { Alert, Notification, NotificationStatus, NotificationSubject } from '../../api/client'
import Panel from '../../components/Panel'
import { formatTime } from '../../lib/time'

const subjects: Partial<Record<NotificationSubject, string>> = {
  'alert-fired': 'Fired',
  'alert-reminder': 'Reminder',
  'alert-resolved': 'Resolved',
}

const statuses: Record<NotificationStatus, { word: string; className: string }> = {
  queued: { word: 'Queued', className: 'text-muted' },
  retrying: { word: 'Retrying', className: 'text-pend' },
  sent: { word: 'Sent', className: 'text-ok' },
  failed: { word: 'Failed', className: 'font-medium text-fire' },
}

/** Who an Alert told, about what, and whether it got through. */
export default function AlertNotifications({ alert, notifications }: { alert: Alert; notifications: Notification[] | null | undefined }) {
  return (
    <Panel title="Notifications" action={<span className="text-xs text-muted">{audience(alert)}</span>}>
      {notifications === null ? (
        <p role="alert" className="px-5 py-4 text-sm text-fire">
          Couldn’t load the Notifications.
        </p>
      ) : notifications === undefined ? (
        <p className="px-5 py-4 text-sm text-muted">Loading…</p>
      ) : notifications.length === 0 ? (
        <p className="px-5 py-4 text-sm text-muted">No Notifications.</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-xs text-muted">
              <tr>
                <th className="px-5 py-2 font-normal">Queued</th>
                <th className="px-5 py-2 font-normal">To</th>
                <th className="px-5 py-2 font-normal">About</th>
                <th className="px-5 py-2 font-normal">Status</th>
                <th className="px-5 py-2 font-normal">Attempts</th>
              </tr>
            </thead>
            <tbody>
              {notifications.map((n) => (
                <tr key={n.id} className="border-t border-line align-top">
                  <td className="px-5 py-2.5 whitespace-nowrap text-muted">{formatTime(n.queuedAt)}</td>
                  <td className="px-5 py-2.5">{n.personName}</td>
                  <td className="px-5 py-2.5">{subjects[n.subject] ?? n.subject}</td>
                  <td className="px-5 py-2.5">
                    <span className={statuses[n.status].className}>{statuses[n.status].word}</span>
                    {n.lastError && n.status !== 'sent' && <div className="text-xs text-muted">{n.lastError}</div>}
                  </td>
                  <td className="px-5 py-2.5 tabular-nums">{n.attempts}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  )
}

// Recipients are the Room's subscribers when the Alert fires; changing them later doesn't change who this Alert tells.
function audience(alert: Alert) {
  if (alert.roomId === null) return 'Its Device was Unassigned, so it tells nobody.'
  if (alert.status === 'pending') return 'Nobody is told before it fires. Recipients are fixed when it fires.'
  return 'Recipients were fixed when it fired.'
}
