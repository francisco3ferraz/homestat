import { Link, useNavigate } from 'react-router'
import type { Alert } from '../../api/client'
import { useHomeData } from '../../home/context'
import { formatTime } from '../../lib/time'
import { alertPath, describeWhere, isStale, staleHint } from './alert'
import AlertStatus from './AlertStatus'
import { describeResolveReason, describeRule, formatAlertValue } from './rules'

/** Alerts as rows, each opening its own page, with where they happened unless the table is about one Device. */
export default function AlertTable({ alerts, showWhere = false }: { alerts: Alert[]; showWhere?: boolean }) {
  const { metrics, devices, rooms } = useHomeData()
  const navigate = useNavigate()

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="text-left text-xs text-muted">
          <tr>
            <th className="px-5 py-2 font-normal">Status</th>
            <th className="px-5 py-2 font-normal">Rule</th>
            {showWhere && <th className="px-5 py-2 font-normal">Room · Device</th>}
            <th className="px-5 py-2 font-normal">Value</th>
            <th className="px-5 py-2 font-normal">Fired</th>
            <th className="px-5 py-2 font-normal">Resolved</th>
          </tr>
        </thead>
        <tbody>
          {alerts.map((alert) => {
            const where = describeWhere(alert, devices, rooms)
            const stale = isStale(alert, devices)
            return (
              // The rule's link opens the Alert from the keyboard; the rest of the row is a larger target for the pointer.
              <tr
                key={alert.id}
                onClick={() => navigate(alertPath(alert.id))}
                className="cursor-pointer border-t border-line hover:bg-sunk/60"
              >
                <td className="px-5 py-2.5">
                  <AlertStatus status={alert.status} />
                  {stale && (
                    <div className="text-xs text-muted italic" title={staleHint}>
                      stale
                    </div>
                  )}
                </td>
                <td className="px-5 py-2.5">
                  <Link to={alertPath(alert.id)} className="font-medium hover:underline">
                    {describeRule(alert, metrics)}
                  </Link>
                </td>
                {showWhere && (
                  <td className="px-5 py-2.5">
                    {where.room}
                    <span className="text-muted"> · {where.device}</span>
                  </td>
                )}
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
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
