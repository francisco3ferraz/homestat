import { useState, type FormEvent } from 'react'
import { api } from '../api/client'

const inputClass = 'h-9 rounded-lg border border-line bg-card px-3 text-sm text-ink outline-none focus:border-ink/40'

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
    <main className="flex min-h-screen items-center justify-center px-4">
      <div className="w-full max-w-sm">
        <div className="mb-8 flex items-center justify-center gap-2 text-[15px] font-semibold tracking-tight">
          <span aria-hidden className="size-2.5 rounded-full bg-ink" />
          Homestat
        </div>
        <div className="rounded-2xl border border-line bg-card p-8">
          <h1 className="text-xl font-semibold tracking-tight">Log in</h1>
          <form className="mt-6 grid gap-4" onSubmit={logIn}>
            <label className="grid gap-1.5 text-sm">
              Username
              <input name="username" autoComplete="username" defaultValue="admin" required className={inputClass} />
            </label>
            <label className="grid gap-1.5 text-sm">
              Password
              <input name="password" type="password" autoComplete="current-password" required autoFocus className={inputClass} />
            </label>
            <button
              type="submit"
              disabled={busy}
              className="mt-2 h-9 rounded-lg bg-accent text-sm font-medium text-on-accent transition-opacity duration-150 hover:opacity-85 active:scale-[.98] disabled:opacity-50"
            >
              Log in
            </button>
          </form>
          {error && (
            <p role="alert" className="mt-4 text-sm text-fire">
              {error}
            </p>
          )}
        </div>
      </div>
    </main>
  )
}
