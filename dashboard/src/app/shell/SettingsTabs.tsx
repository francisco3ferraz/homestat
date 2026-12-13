import { Link, useLocation } from 'react-router'
import { Highlight } from '../../components/Highlight'
import { settingsPages } from './settingsPages'

// Settings' pages as a row above the page, for screens where the sidebar is narrowed to icons and can't list them.
export default function SettingsTabs() {
  const { pathname } = useLocation()
  return (
    <nav aria-label="Settings" className="mb-6 lg:hidden">
      <ul data-highlight-root className="relative inline-flex flex-wrap gap-0.5 rounded-xl bg-sunk p-1">
        {settingsPages.map(({ path, title }) => {
          const active = pathname === `/settings/${path}`
          return (
            <li key={path}>
              <Link
                to={`/settings/${path}`}
                aria-current={active ? 'page' : undefined}
                className={`relative block rounded-lg px-3 py-1.5 text-sm ${active ? 'text-ink' : 'text-muted hover:text-ink'}`}
              >
                {active && <Highlight group="settings-tabs" className="rounded-lg bg-raised shadow-sm" />}
                <span className="relative">{title}</span>
              </Link>
            </li>
          )
        })}
      </ul>
    </nav>
  )
}
