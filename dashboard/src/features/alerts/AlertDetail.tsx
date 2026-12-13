import { Link, useParams } from 'react-router'
import type { Alert } from '../../api/client'
import PageHeading from '../../components/PageHeading'
import ReadingValue from '../../components/ReadingValue'
import { useHomeData } from '../../home/context'
import { deviceName, devicePath } from '../devices/device'
import { isStale, staleHint } from './alert'
import AlertChart from './AlertChart'
import AlertNotifications from './AlertNotifications'
import AlertStatus from './AlertStatus'
import AlertTimeline from './AlertTimeline'
import { describeRule, formatAlertValue } from './rules'
import { useAlert, useAlertNotifications } from './useAlert'

/** One Alert completely: what it is about, its life, the Readings around it and who it told. */
export default function AlertDetail() {
  const { id = '' } = useParams()
  const { error } = useHomeData()
  const lookup = useAlert(id)

  if (lookup.state === 'loading') return !error && <p className="text-sm text-muted">Loading…</p>
  if (lookup.state === 'not-found') return <PageHeading title="Alert not found" />
  if (lookup.state === 'failed')
    return (
      <p role="alert" className="text-sm text-fire">
        Couldn’t load the Alert.
      </p>
    )
  return <AlertPage alert={lookup.alert} />
}

function AlertPage({ alert }: { alert: Alert }) {
  const { rules } = useHomeData()
  const notifications = useAlertNotifications(alert.id)

  return (
    <>
      <AlertHeading alert={alert} />
      <div className="mb-6 grid gap-6 lg:grid-cols-3">
        <div className="lg:col-span-2">
          <AlertChart alert={alert} />
        </div>
        <AlertTimeline alert={alert} rule={rules?.find((r) => r.id === alert.ruleId)} notifications={notifications ?? undefined} />
      </div>
      <AlertNotifications alert={alert} notifications={notifications} />
    </>
  )
}

function AlertHeading({ alert }: { alert: Alert }) {
  const { devices, rooms, metrics, readings } = useHomeData()
  const device = devices?.find((d) => d.id === alert.deviceId)
  const room = rooms?.find((r) => r.id === alert.roomId)
  const open = alert.status !== 'resolved'
  const latest = readings[alert.deviceId]?.[alert.metric]
  const stale = isStale(alert, devices)

  return (
    <div className="mb-8 flex flex-wrap items-start justify-between gap-4">
      <div className="min-w-0">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
          <h1 className="text-2xl font-semibold tracking-tight">{describeRule(alert, metrics)}</h1>
          <AlertStatus status={alert.status} />
          {stale && (
            <span className="text-xs text-muted italic" title={staleHint}>
              stale: the Device is offline
            </span>
          )}
        </div>
        <p className="mt-1 text-sm text-muted">
          <Link to={devicePath(alert.deviceId)} className="text-ink hover:underline">
            {device ? deviceName(device) : alert.deviceId}
          </Link>{' '}
          {alert.roomId === null ? 'while Unassigned' : `in ${room?.name ?? 'a Room since deleted'}`}
        </p>
      </div>
      <div className="text-right">
        <div className="text-xs text-muted">
          {open && latest ? 'Now' : alert.firedAt ? 'Value when it fired' : 'Value when it started holding'}
        </div>
        <div
          className={`text-2xl font-semibold tracking-tight tabular-nums ${
            alert.status === 'firing' ? 'text-fire' : alert.status === 'pending' ? 'text-pend' : ''
          }`}
        >
          {open && latest ? (
            <ReadingValue reading={latest} unit={metrics?.find((m) => m.key === alert.metric)?.unit ?? null} />
          ) : (
            formatAlertValue(alert, metrics)
          )}
        </div>
      </div>
    </div>
  )
}
