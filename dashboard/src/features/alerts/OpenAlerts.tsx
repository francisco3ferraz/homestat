import { Link } from 'react-router'
import type { Alert } from '../../api/client'
import ReadingValue from '../../components/ReadingValue'
import { useHomeData } from '../../home/context'
import { formatDuration, timeAgo, useNow } from '../../lib/time'
import { alertPath, describeWhere, isStale, staleHint } from './alert'
import { AlertPeriodChart } from './AlertChart'
import AlertStatus from './AlertStatus'
import { describeRule, formatAlertValue } from './rules'
import { useAlertNotifications } from './useAlert'

/** Every Pending and Firing Alert as a card, Firing first. */
export default function OpenAlerts() {
  const { alerts = [] } = useHomeData()
  const open = alerts.filter((a) => a.status !== 'resolved').sort((a, b) => Number(b.status === 'firing') - Number(a.status === 'firing'))

  return (
    <section aria-label="Open Alerts">
      {open.length === 0 ? (
        <p className="rounded-2xl border border-line px-5 py-4 text-sm text-muted">All quiet: no Alert is Firing or Pending.</p>
      ) : (
        <ul className="grid gap-4 md:grid-cols-2">
          {open.map((alert) => (
            <AlertCard key={alert.id} alert={alert} />
          ))}
        </ul>
      )}
    </section>
  )
}

function AlertCard({ alert }: { alert: Alert }) {
  const { devices, rooms, rules, metrics, readings } = useHomeData()
  const now = useNow()
  const where = describeWhere(alert, devices, rooms)
  const sustain = rules?.find((r) => r.id === alert.ruleId)?.sustainSeconds ?? 0
  const latest = readings[alert.deviceId]?.[alert.metric]
  const firing = alert.status === 'firing'
  const stale = isStale(alert, devices)

  return (
    <li className={`rounded-2xl border p-4 ${firing ? 'border-fire/50' : 'border-pend/50'}`}>
      <div className="flex items-center justify-between gap-3">
        <span className="flex items-center gap-2">
          <AlertStatus status={alert.status} />
          {stale && (
            <span className="text-xs text-muted italic" title={staleHint}>
              stale: the Device is offline
            </span>
          )}
        </span>
        <span className="text-xs text-muted">
          {alert.firedAt ? `fired ${timeAgo(alert.firedAt, now)}` : `holding since ${timeAgo(alert.startedAt, now)}`}
        </span>
      </div>
      <div className={`mt-3 text-2xl font-semibold tracking-tight tabular-nums ${firing ? 'text-fire' : 'text-pend'}`}>
        {latest ? (
          <ReadingValue reading={latest} unit={metrics?.find((m) => m.key === alert.metric)?.unit ?? null} />
        ) : (
          formatAlertValue(alert, metrics)
        )}
      </div>
      <div className="mt-1 font-medium">
        {where.room} · {where.device}
      </div>
      <div className="text-sm text-muted">
        <Link to={alertPath(alert.id)} className="text-ink hover:underline">
          {describeRule(alert, metrics)}
        </Link>
        {sustain > 0 && ` for ${formatDuration(sustain)}`}
      </div>
      <div className="mt-3">
        <AlertPeriodChart alert={alert} />
      </div>
      <p className="mt-2 text-xs text-muted">{firing ? <Notified alert={alert} /> : untilFires(alert, sustain, now)}</p>
    </li>
  )
}

// A Pending Alert fires once its condition has held for the rule's sustain, at the first Reading after that.
function untilFires(alert: Alert, sustain: number, now: number) {
  const left = (Date.parse(alert.startedAt) + sustain * 1000 - now) / 1000
  const when =
    left <= 0 ? 'Fires at its next Reading' : left < 60 ? 'Fires within a minute' : `Fires in ${formatDuration(Math.ceil(left / 60) * 60)}`
  return `${when} if it still holds. Nobody has been told yet.`
}

// Who the Alert told when it fired: its Room's subscribers then, each sent one fired Notification.
function Notified({ alert }: { alert: Alert }) {
  const notifications = useAlertNotifications(alert.id)
  if (alert.roomId === null) return 'Its Device was Unassigned, so nobody was told.'
  if (notifications === undefined) return null
  if (notifications === null) return 'Couldn’t load who was told.'
  const fired = notifications.filter((n) => n.subject === 'alert-fired')
  if (fired.length === 0) return 'Its Room had no subscribers, so nobody was told.'
  const sent = fired.filter((n) => n.status === 'sent').length
  const failed = fired.filter((n) => n.status === 'failed').length
  return (
    <>
      Notified {sent} of {fired.length} subscriber{fired.length === 1 ? '' : 's'}
      {failed > 0 && <span className="font-medium text-fire"> · {failed} failed</span>}
    </>
  )
}
