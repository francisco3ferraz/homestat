import { useState } from 'react'
import AlertLog from './AlertLog.tsx'
import AlertRules from './AlertRules.tsx'
import NotificationLog from './NotificationLog.tsx'
import Persons from './Persons.tsx'
import Metrics from './Metrics.tsx'
import History from './History.tsx'
import { useHomeData } from './shell/homeContext'

// The sections of the single page from before the shell that no new view holds yet, shown under the Overview.
export default function OldOverview() {
  const home = useHomeData()
  const { devices, rooms, metrics, rules, alerts, persons, notifications } = home
  const [alertFilter, setAlertFilter] = useState<string>()

  // Shows nothing while the home loads: the Overview above says it is loading.
  return (
    <div className="legacy">
      {devices === undefined ||
      rooms === undefined ||
      metrics === undefined ||
      rules === undefined ||
      alerts === undefined ||
      persons === undefined ||
      notifications === undefined ? null : (
        <>
          <AlertLog
            alerts={alerts}
            devices={devices}
            rooms={rooms}
            metrics={metrics}
            notifications={notifications}
            onShowNotifications={(id) => {
              setAlertFilter(id)
              document.getElementById('notification-log-heading')?.scrollIntoView()
            }}
          />
          <NotificationLog
            notifications={notifications}
            persons={persons}
            alertId={alertFilter}
            onClearAlert={() => setAlertFilter(undefined)}
          />
          <History devices={devices} metrics={metrics} home={home} />
          <Persons persons={persons} rooms={rooms} home={home} />
          <AlertRules rules={rules} devices={devices} rooms={rooms} metrics={metrics} home={home} />
          <Metrics metrics={metrics} home={home} />
        </>
      )}
    </div>
  )
}
