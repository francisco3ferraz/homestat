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
import ThemeSwitch from './shell/ThemeSwitch'
import { useHome } from './useHome'

export default function Dashboard({ onLoggedOut }: { onLoggedOut: () => void }) {
  const home = useHome(onLoggedOut)
  const { devices, rooms, metrics, conflicts, rules, alerts, persons, notifications, live, error } = home
  const [alertFilter, setAlertFilter] = useState<string>()

  return (
    <>
      <header className="flex h-14 items-center justify-between gap-4 border-b border-line bg-card px-4 sm:px-8">
        <span className="flex items-center gap-2 text-[15px] font-semibold tracking-tight">
          <span aria-hidden className="size-2.5 rounded-full bg-ink" />
          Homestat
        </span>
        <span className="flex items-center gap-4">
          <span className={`inline-flex items-center gap-1.5 text-xs ${live ? 'text-muted' : 'text-pend'}`}>
            <span aria-hidden className={`size-1.5 rounded-full ${live ? 'bg-ok' : 'animate-pulse bg-pend'}`} />
            <span>{live ? 'Live' : 'Reconnecting…'}</span>
          </span>
          <ThemeSwitch />
          <button
            type="button"
            className="text-xs text-muted hover:text-ink"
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
      <main className="legacy px-4 py-6 sm:px-8">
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
