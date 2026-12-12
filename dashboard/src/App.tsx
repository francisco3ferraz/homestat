import { useCallback, useEffect, useState } from 'react'
import { api } from './api/client'
import Dashboard from './Dashboard.tsx'
import Login from './Login.tsx'

type SessionState = 'checking' | 'logged-in' | 'logged-out'

// Nothing about the home loads until the admin has logged in. The dashboard mounts only then, so it opens its event
// stream afresh after every login.
export default function App() {
  const [session, setSession] = useState<SessionState>('checking')
  const markLoggedOut = useCallback(() => setSession('logged-out'), [])

  useEffect(() => {
    // Only a 401 means logged out; if the server can't be reached the dashboard says so and keeps retrying.
    api
      .GET('/api/session')
      .then(({ response }) => setSession(response.status === 401 ? 'logged-out' : 'logged-in'))
      .catch(() => setSession('logged-in'))
  }, [])

  useEffect(() => {
    const path = session === 'logged-out' ? '/login' : session === 'logged-in' ? '/' : undefined
    if (path && window.location.pathname !== path) window.history.replaceState(null, '', path)
  }, [session])

  if (session === 'checking') return null
  if (session === 'logged-out') return <Login onLoggedIn={() => setSession('logged-in')} />
  return <Dashboard onLoggedOut={markLoggedOut} />
}
