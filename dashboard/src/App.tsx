import { useCallback, useEffect, useState } from 'react'
import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation, useParams, type Location } from 'react-router'
import { api } from './api/client'
import Login from './Login.tsx'
import DeviceCard from './DeviceCard.tsx'
import Devices from './devices/Devices'
import { deviceName } from './homeState'
import Overview from './overview/Overview'
import Rooms from './Rooms.tsx'
import { useHomeData } from './shell/homeContext'
import NotFound from './shell/NotFound'
import PageHeading from './shell/PageHeading'
import Placeholder from './shell/Placeholder'
import { settingsHome, settingsPages } from './shell/settingsPages'
import Shell from './shell/Shell'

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

// The old page's card for one Device: its Readings and Alerts, Room, Rename and Forget.
function DevicePage() {
  const { id } = useParams()
  const home = useHomeData()
  if (home.devices === undefined) return null
  const device = home.devices.find((d) => d.id === id)
  if (!device) return <PageHeading title="Device not found" />
  return (
    <>
      <PageHeading title={deviceName(device)} />
      <ul className="legacy devices">
        <DeviceCard device={device} rooms={home.rooms ?? []} home={home} />
      </ul>
    </>
  )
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
            <Route path="devices/:id" element={<DevicePage />} />
            <Route path="alerts" element={<Placeholder title="Alerts" />} />
            <Route path="alerts/:id" element={<Placeholder title="Alert" />} />
            <Route path="settings" element={<Navigate to={settingsHome} replace />} />
            {settingsPages.map(({ path, title }) => (
              <Route key={path} path={`settings/${path}`} element={path === 'rooms' ? <Rooms /> : <Placeholder title={title} />} />
            ))}
            <Route path="*" element={<NotFound />} />
          </Route>
        </Route>
      </Routes>
    </BrowserRouter>
  )
}
