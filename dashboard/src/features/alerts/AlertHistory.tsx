import type { Device } from '../../api/client'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import AlertTable from './AlertTable'

/** The Device's Alerts, newest first, each opening its own page. */
export default function AlertHistory({ device }: { device: Device }) {
  const { alerts } = useHomeData()
  const own = (alerts ?? []).filter((a) => a.deviceId === device.id)

  return (
    <Panel title="Alert history">
      {own.length === 0 ? <p className="px-5 py-4 text-sm text-muted">No Alerts on this Device.</p> : <AlertTable alerts={own} />}
    </Panel>
  )
}
