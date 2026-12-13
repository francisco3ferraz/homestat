import { Link } from 'react-router'
import type { Device } from '../../api/client'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import { alertPath } from './alert'
import AlertStatus from './AlertStatus'
import { describeResolveReason, describeRule, formatAlertValue } from './rules'

const formatTime = (time: string) => new Date(time).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })

/** The Device's Alerts, newest first, each opening its own page. */
export default function AlertHistory({ device }: { device: Device }) {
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
