import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation, type Location } from 'react-router'
import { api } from '../api/client'
import Login from './Login.tsx'
import AlertDetail from '../features/alerts/AlertDetail'
import Alerts from '../features/alerts/Alerts'
import DeviceDetail from '../features/devices/DeviceDetail'
import Devices from '../features/devices/Devices'
import Metrics from '../features/metrics/Metrics'
import Overview from '../features/overview/Overview'
import Persons from '../features/persons/Persons'
import Rooms from '../features/rooms/Rooms'
import NotFound from './shell/NotFound'
import Placeholder from './shell/Placeholder'
import { settingsHome, settingsPages } from './shell/settingsPages'
import Shell from './shell/Shell'

const settingsViews: Partial<Record<(typeof settingsPages)[number]['path'], ReactNode>> = {
  rooms: <Rooms />,
  persons: <Persons />,
  metrics: <Metrics />,
}

type SessionState = 'checking' | 'logged-in' | 'logged-out'

// The page asked for before login sends the Admin there, carried in history state so the login page's own URL stays
// /login.
type LoginState = { from?: Location } | null

function RequireLogin({ session }: { session: SessionState }) {
  const location = useLocation()
  if (session === 'checking') return null
  if (session === 'logged-out') return <Navigate to="/login" replace state={{ from: location } satisfies LoginState} />
  return <Outlet />
}

function LoginPage({ session, onLoggedIn }: { session: SessionState; onLoggedIn: () => void }) {
  const from = (useLocation().state as LoginState)?.from
  if (session === 'checking') return null
  if (session === 'logged-in') return <Navigate to={from ?? '/'} replace />
  return <Login onLoggedIn={onLoggedIn} />
}

// Nothing about the home loads until the Admin has logged in.
export default function App() {
  const [session, setSession] = useState<SessionState>('checking')
  const markLoggedIn = useCallback(() => setSession('logged-in'), [])
  const markLoggedOut = useCallback(() => setSession('logged-out'), [])

  useEffect(() => {
    // Only a 401 means logged out; if the server can't be reached the dashboard says so and keeps retrying.
    api
      .GET('/api/session')
      .then(({ response }) => setSession(response.status === 401 ? 'logged-out' : 'logged-in'))
      .catch(() => setSession('logged-in'))
  }, [])

  return (
    <BrowserRouter>
      <Routes>
        <Route path="/login" element={<LoginPage session={session} onLoggedIn={markLoggedIn} />} />
        <Route element={<RequireLogin session={session} />}>
          <Route element={<Shell onLoggedOut={markLoggedOut} />}>
            <Route index element={<Overview />} />
            <Route path="devices" element={<Devices />} />
            <Route path="devices/:id" element={<DeviceDetail />} />
            <Route path="alerts" element={<Alerts />} />
            <Route path="alerts/:id" element={<AlertDetail />} />
            <Route path="settings" element={<Navigate to={settingsHome} replace />} />
            {settingsPages.map(({ path, title }) => (
              <Route key={path} path={`settings/${path}`} element={settingsViews[path] ?? <Placeholder title={title} />} />
            ))}
            <Route path="*" element={<NotFound />} />
          </Route>
        </Route>
      </Routes>
    </BrowserRouter>
  )
}
