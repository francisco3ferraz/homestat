import { useRef } from 'react'
import { Outlet, useLocation } from 'react-router'
import { api } from '../../api/client'
import { useHome } from '../../home/useHome'
import Header from './Header'
import { HomeContext } from '../../home/context'
import { useLiftIn } from '../../lib/motion'
import SettingsTabs from './SettingsTabs'
import Sidebar from './Sidebar'

// The frame around every view once logged in. It loads the home here, above the routes, so the event stream stays
// open while the Admin moves between views; it mounts afresh after each login, so each login opens a new stream.
// onLoggedOut must keep its identity: a new one reopens the stream.
export default function Shell({ onLoggedOut }: { onLoggedOut: () => void }) {
  const home = useHome(onLoggedOut)
  const { pathname } = useLocation()
  const page = useRef<HTMLElement>(null)
  useLiftIn(page)

  function logOut() {
    api
      .POST('/api/logout')
      .catch(() => undefined)
      .then(onLoggedOut)
  }

  return (
    <HomeContext value={home}>
      <div className="flex min-h-screen">
        <Sidebar onLogOut={logOut} />
        <div className="min-w-0 flex-1 lg:py-2 lg:pr-2">
          <div className="min-h-full bg-card lg:rounded-2xl lg:border lg:border-line">
            <Header />
            <main ref={page} className="mx-auto max-w-6xl px-4 pt-4 pb-28 sm:px-8">
              {home.error && (
                <p role="alert" className="mb-6 rounded-lg border border-fire/40 px-4 py-2 text-sm text-fire">
                  {home.error}
                </p>
              )}
              {(pathname === '/settings' || pathname.startsWith('/settings/')) && <SettingsTabs />}
              <Outlet />
            </main>
          </div>
        </div>
      </div>
    </HomeContext>
  )
}
