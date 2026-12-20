import type { ReactNode } from 'react'
import { Link, useLocation } from 'react-router'
import { attentionItems } from '../../features/overview/attention'
import { connectionLost } from '../../features/status/status'
import Glyph from '../../components/Glyph'
import { useHomeData } from '../../home/context'
import { Highlight } from '../../components/Highlight'
import { settingsHome, settingsPages } from './settingsPages'
import ThemeSwitch from './ThemeSwitch'

const icons = {
  overview: <path d="M3 10.5 12 3l9 7.5V20a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z" />,
  devices: (
    <>
      <rect x="5" y="5" width="14" height="14" rx="2" />
      <path d="M9 1v4M15 1v4M9 19v4M15 19v4M1 9h4M1 15h4M19 9h4M19 15h4" />
    </>
  ),
  compare: <path d="M3 3v18h18M7 15l4-6 4 3 5-7M7 19l4-3 4 1 5-4" />,
  firmware: <path d="M12 3v12M7 10l5 5 5-5M4 21h16" />,
  alerts: <path d="M6 8a6 6 0 1 1 12 0c0 7 3 9 3 9H3s3-2 3-9M10.3 21a1.94 1.94 0 0 0 3.4 0" />,
  settings: (
    <>
      <circle cx="12" cy="12" r="3" />
      <path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06A1.65 1.65 0 0 0 4.6 15a1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06A1.65 1.65 0 0 0 9 4.6a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06A1.65 1.65 0 0 0 19.4 9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z" />
    </>
  ),
  logOut: <path d="M15 4h3a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-3M10 17l5-5-5-5M15 12H4" />,
}

function Icon({ name }: { name: keyof typeof icons }) {
  return <Glyph>{icons[name]}</Glyph>
}

// A count beside the label, or a dot on the icon when the sidebar is narrowed to icons. Its words are for screen
// readers, which otherwise hear a bare number.
function Badge({ count, what, firing = false }: { count: number; what: string; firing?: boolean }) {
  if (count === 0) return null
  return (
    <>
      <span
        aria-hidden
        className={`absolute -top-0.5 left-4 size-1.5 rounded-full lg:hidden ${firing ? 'animate-pulse bg-fire' : 'bg-muted'}`}
      />
      <span
        aria-hidden
        className={`hidden items-center gap-1.5 text-xs tabular-nums lg:inline-flex ${firing ? 'font-medium text-fire' : 'text-muted'}`}
      >
        {firing && <span className="size-1.5 animate-pulse rounded-full bg-fire" />}
        {count}
      </span>
      <span className="sr-only">
        , {count} {what}
      </span>
    </>
  )
}

function ConnectionLostMark() {
  return (
    <>
      <span aria-hidden className="absolute -top-0.5 left-4 size-1.5 rounded-full bg-fire lg:hidden" />
      <span aria-hidden className="hidden size-1.5 rounded-full bg-fire lg:inline-block" />
      <span className="sr-only">, the backend lost a connection</span>
    </>
  )
}

function NavItem({
  to,
  icon,
  label,
  active,
  children,
}: {
  to: string
  icon: keyof typeof icons
  label: string
  active: boolean
  children?: ReactNode
}) {
  return (
    <Link
      to={to}
      aria-current={active ? 'page' : undefined}
      className={`relative flex items-center gap-3 rounded-lg px-3 py-2 text-sm ${active ? 'font-medium text-ink' : 'text-muted hover:text-ink'}`}
    >
      {active && <Highlight group="sidebar" className="rounded-lg bg-raised shadow-sm ring-1 ring-line" />}
      <span className="relative flex w-full items-center gap-3">
        <Icon name={icon} />
        <span className="sr-only flex-1 lg:not-sr-only">{label}</span>
        {children}
      </span>
    </Link>
  )
}

function within(path: string, section: string) {
  return path === section || path.startsWith(`${section}/`)
}

export default function Sidebar({ onLogOut }: { onLogOut: () => void }) {
  const { pathname } = useLocation()
  const home = useHomeData()
  const { devices, alerts, status } = home
  const attention = attentionItems(home).length
  const unassigned = devices?.filter((d) => d.roomId === null).length ?? 0
  const firing = alerts?.filter((a) => a.status === 'firing').length ?? 0
  const inSettings = within(pathname, '/settings')

  return (
    <aside className="sticky top-0 flex h-screen w-16 shrink-0 flex-col lg:w-56">
      <div className="flex h-16 items-center gap-2 px-6 text-[15px] font-semibold tracking-tight">
        <span aria-hidden className="size-2.5 shrink-0 rounded-full bg-ink" />
        <span className="sr-only lg:not-sr-only">Homestat</span>
      </div>
      <nav aria-label="Main" data-highlight-root className="relative flex flex-1 flex-col gap-0.5 px-3 py-2">
        <NavItem to="/" icon="overview" label="Overview" active={pathname === '/'}>
          <Badge count={attention} what="need your attention" />
        </NavItem>
        <NavItem to="/devices" icon="devices" label="Devices" active={within(pathname, '/devices')}>
          <Badge count={unassigned} what="Unassigned" />
        </NavItem>
        <NavItem to="/compare" icon="compare" label="Compare" active={within(pathname, '/compare')} />
        <NavItem to="/alerts" icon="alerts" label="Alerts" active={within(pathname, '/alerts')}>
          <Badge count={firing} what="Firing" firing />
        </NavItem>
        <NavItem to="/firmware" icon="firmware" label="Firmware" active={within(pathname, '/firmware')} />
        <NavItem to={settingsHome} icon="settings" label="Settings" active={inSettings}>
          {connectionLost(status) && <ConnectionLostMark />}
        </NavItem>
        {inSettings && (
          <ul className="hidden lg:block">
            {settingsPages.map(({ path: page, title: label }) => {
              const active = pathname === `/settings/${page}`
              return (
                <li key={page}>
                  <Link
                    to={`/settings/${page}`}
                    aria-current={active ? 'page' : undefined}
                    className={`block py-1.5 pl-11 text-sm ${active ? 'font-medium text-ink' : 'text-muted hover:text-ink'}`}
                  >
                    {label}
                  </Link>
                </li>
              )
            })}
          </ul>
        )}
      </nav>
      <div className="flex flex-col gap-3 px-3 pb-5 lg:px-4">
        <ThemeSwitch />
        <button
          type="button"
          onClick={onLogOut}
          className="flex w-full items-center justify-center gap-2 rounded-lg border border-line bg-card py-1.5 text-xs text-muted transition-colors duration-150 hover:bg-sunk hover:text-ink"
        >
          <Icon name="logOut" />
          <span className="sr-only lg:not-sr-only">Log out</span>
        </button>
      </div>
    </aside>
  )
}
