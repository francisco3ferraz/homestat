import { useState, type FormEvent } from 'react'
import { api } from './api/client'

export default function Login({ onLoggedIn }: { onLoggedIn: () => void }) {
  const [error, setError] = useState<string>()
  const [busy, setBusy] = useState(false)

  async function logIn(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    setBusy(true)
    const result = await api
      .POST('/api/login', { body: { username: form.get('username') as string, password: form.get('password') as string } })
      .catch(() => undefined)
    setBusy(false)
    if (result?.response.ok) onLoggedIn()
    else if (result?.response.status === 401) setError('Wrong username or password.')
    else setError(result ? `Couldn't log in: server error ${result.response.status}` : "Couldn't log in: the server is unreachable")
  }

  return (
    <>
      <header className="topbar">
        <span className="brand">Homestat</span>
      </header>
      <main className="login">
        <h1>Log in</h1>
        <form className="login-form" onSubmit={logIn}>
          <label>
            Username
            <input name="username" autoComplete="username" defaultValue="admin" required />
          </label>
          <label>
            Password
            <input name="password" type="password" autoComplete="current-password" required autoFocus />
          </label>
          <button type="submit" disabled={busy}>
            Log in
          </button>
        </form>
        {error && (
          <p role="alert" className="error">
            {error}
          </p>
        )}
      </main>
    </>
  )
}
