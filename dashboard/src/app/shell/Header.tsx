import { Link, useLocation } from 'react-router'
import type { Home } from '../../home/useHome'
import { useHomeData } from '../../home/context'
import { describeRule } from '../../features/alerts/rules'
import { connectionLost } from '../../features/status/status'
import { settingsHome, settingsPages } from './settingsPages'

type Crumb = { label: string; to?: string }

function crumbsFor(pathname: string, home: Pick<Home, 'devices' | 'alerts' | 'metrics'>): Crumb[] {
  const [section, id, ...rest] = pathname.split('/').filter(Boolean)
  if (section === undefined) return [{ label: 'Overview' }]
  if (rest.length === 0 && section === 'devices') {
    if (id === undefined) return [{ label: 'Devices' }]
    // An unnamed Device goes by its ID, as it does everywhere else.
    const device = home.devices?.find((d) => d.id === id)
    return [{ label: 'Devices', to: '/devices' }, { label: device?.name ?? id }]
  }
  if (rest.length === 0 && section === 'alerts') {
    if (id === undefined) return [{ label: 'Alerts' }]
    // An Alert older than the log isn't in the home, so it goes by the plain word.
    const alert = home.alerts?.find((a) => a.id === id)
    return [{ label: 'Alerts', to: '/alerts' }, { label: alert ? describeRule(alert, home.metrics) : 'Alert' }]
  }
  if (section === 'compare' && id === undefined) return [{ label: 'Compare' }]
  if (section === 'firmware' && id === undefined) return [{ label: 'Firmware' }]
  const settingsPage = settingsPages.find((p) => p.path === id)
  if (rest.length === 0 && section === 'settings' && settingsPage) {
    return [{ label: 'Settings', to: settingsHome }, { label: settingsPage.title }]
  }
  return [{ label: 'Not found' }]
}

function Breadcrumbs() {
  const { pathname } = useLocation()
  const crumbs = crumbsFor(pathname, useHomeData())
  return (
    <nav aria-label="Breadcrumbs" className="min-w-0">
      <ol className="flex items-center gap-2 text-sm">
        {crumbs.map((crumb, i) => (
          <li key={i} className="flex min-w-0 items-center gap-2">
            {i > 0 && (
              <span aria-hidden className="text-line">
                /
              </span>
            )}
            {crumb.to ? (
              <Link to={crumb.to} className="text-muted hover:text-ink">
                {crumb.label}
              </Link>
            ) : (
              <span aria-current="page" className="truncate text-muted">
                {crumb.label}
              </span>
            )}
          </li>
        ))}
      </ol>
    </nav>
  )
}

// Whether the event stream is open, and so whether what the page shows is current. An open stream from a backend that
// lost the broker or the database still brings no Readings.
const liveStates = {
  live: { label: 'Live', text: 'text-muted', dot: 'bg-ok' },
  starved: { label: 'Live · no Readings arriving', text: 'text-pend', dot: 'bg-pend' },
  reconnecting: { label: 'Reconnecting…', text: 'text-pend', dot: 'animate-pulse bg-pend' },
}

function LiveIndicator() {
  const { live, status } = useHomeData()
  const state = liveStates[!live ? 'reconnecting' : connectionLost(status) ? 'starved' : 'live']
  return (
    <span className={`inline-flex shrink-0 items-center gap-1.5 text-xs ${state.text}`}>
      <span aria-hidden className={`size-1.5 rounded-full ${state.dot}`} />
      <span>{state.label}</span>
    </span>
  )
}

export default function Header() {
  return (
    <header className="flex h-14 items-center justify-between gap-4 px-4 sm:px-8">
      <Breadcrumbs />
      <LiveIndicator />
    </header>
  )
}
