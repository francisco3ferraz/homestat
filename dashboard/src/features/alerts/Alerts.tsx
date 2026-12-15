import { useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import type { AlertRule } from '../../api/client'
import { primaryButton } from '../../components/buttons'
import { Highlight } from '../../components/Highlight'
import PageHeading from '../../components/PageHeading'
import { useHomeData } from '../../home/context'
import AlertRules from './AlertRules'
import AlertTable from './AlertTable'
import NotificationLog from './NotificationLog'
import OpenAlerts from './OpenAlerts'
import RuleDialog from './RuleDialog'

const tabs = ['firing', 'log', 'rules', 'notifications'] as const
type Tab = (typeof tabs)[number]

type Editing = { rule?: AlertRule }

/** Everything about alerting, one tab at a time, the tab kept in the URL. */
export default function Alerts() {
  const { alerts, rules, metrics, error } = useHomeData()
  const [params] = useSearchParams()
  const [editing, setEditing] = useState<Editing>()
  const tab: Tab = tabs.find((t) => t === params.get('tab')) ?? 'firing'
  const firing = alerts?.filter((a) => a.status === 'firing').length ?? 0

  const labels: Record<Tab, ReactNode> = {
    firing: (
      <>
        Firing &amp; Pending
        {/* Drawn like the sidebar's count, and like it shown only when something is Firing. */}
        {firing > 0 && (
          <span className="ml-1.5 inline-flex items-center gap-1.5 text-xs font-medium text-fire tabular-nums">
            <span aria-hidden className="size-1.5 animate-pulse rounded-full bg-fire" />
            {firing}
          </span>
        )}
      </>
    ),
    log: 'Log',
    rules: 'Rules',
    notifications: 'Notifications',
  }

  return (
    <>
      <PageHeading title="Alerts" />
      {/* The tab's own action sits at the end of the row at the tabs' height, so changing tabs never moves the page. */}
      <div className="mb-6 flex items-center justify-between gap-3">
        <nav aria-label="Alerts tabs" className="min-w-0 overflow-x-auto">
          <ul data-highlight-root className="relative inline-flex gap-0.5 rounded-xl bg-sunk p-1">
            {tabs.map((t) => {
              const active = t === tab
              return (
                <li key={t}>
                  <Link
                    to={{ search: `?tab=${t}` }}
                    aria-current={active ? 'page' : undefined}
                    className={`relative block rounded-lg px-3 py-1.5 text-sm whitespace-nowrap ${active ? 'text-ink' : 'text-muted hover:text-ink'}`}
                  >
                    {active && <Highlight group="alerts-tabs" className="rounded-lg bg-raised shadow-sm" />}
                    <span className="relative">{labels[t]}</span>
                  </Link>
                </li>
              )
            })}
          </ul>
        </nav>
        {tab === 'rules' && (
          <button
            type="button"
            disabled={!metrics?.length}
            title={metrics?.length ? undefined : 'Rules can be added once Devices announce some Metrics.'}
            onClick={() => setEditing({})}
            className={`${primaryButton} h-10 shrink-0 rounded-xl px-4`}
          >
            New rule
          </button>
        )}
      </div>

      {alerts === undefined || rules === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : tab === 'firing' ? (
        <OpenAlerts />
      ) : tab === 'log' ? (
        <>
          <section aria-label="Alert log" className="overflow-hidden rounded-2xl border border-line">
            {alerts.length === 0 ? (
              <p className="px-5 py-4 text-sm text-muted">No Alerts yet.</p>
            ) : (
              <AlertTable alerts={alerts} showWhere />
            )}
          </section>
          <p className="mt-2 text-xs text-muted">Every Pending and Firing Alert, and the latest 200 Resolved.</p>
        </>
      ) : tab === 'rules' ? (
        <AlertRules onEdit={(rule) => setEditing({ rule })} />
      ) : (
        <NotificationLog />
      )}

      {editing && <RuleDialog rule={editing.rule} onClose={() => setEditing(undefined)} />}
    </>
  )
}
