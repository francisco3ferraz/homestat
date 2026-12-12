import { useState } from 'react'
import { api } from './api/client'
import AlertLog from './AlertLog.tsx'
import AlertRules from './AlertRules.tsx'
import MetricConflicts from './MetricConflicts.tsx'
import NotificationLog from './NotificationLog.tsx'
import Persons from './Persons.tsx'
import Metrics from './Metrics.tsx'
import History from './History.tsx'
import Rooms from './Rooms.tsx'
import UnassignedDevices from './UnassignedDevices.tsx'
import { useHome } from './useHome'

export default function Dashboard({ onLoggedOut }: { onLoggedOut: () => void }) {
  const home = useHome(onLoggedOut)
  const { devices, rooms, metrics, conflicts, rules, alerts, persons, notifications, live, error } = home
  const [alertFilter, setAlertFilter] = useState<string>()

  return (
    <>
      <header className="topbar">
        <span className="brand">Homestat</span>
        <span className="topbar-end">
          <span className={live ? 'badge online' : 'badge offline'}>{live ? 'Live' : 'Reconnecting…'}</span>
          <button
            type="button"
            onClick={() =>
              api
                .POST('/api/logout')
                .catch(() => undefined)
                .then(onLoggedOut)
            }
          >
            Log out
          </button>
        </span>
      </header>
      <main>
        {error && (
          <p role="alert" className="error">
            {error}
          </p>
        )}
        {devices === undefined ||
        rooms === undefined ||
        metrics === undefined ||
        conflicts === undefined ||
        rules === undefined ||
        alerts === undefined ||
        persons === undefined ||
        notifications === undefined ? (
          !error && <p>Loading…</p>
        ) : (
          <>
            <MetricConflicts conflicts={conflicts} devices={devices} metrics={metrics} home={home} />
            <Rooms devices={devices} rooms={rooms} home={home} />
            <UnassignedDevices devices={devices.filter((d) => d.roomId === null)} rooms={rooms} home={home} />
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
      </main>
    </>
  )
}
