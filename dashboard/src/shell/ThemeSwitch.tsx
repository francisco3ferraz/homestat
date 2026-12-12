import { useState } from 'react'
import { flushSync } from 'react-dom'
import { reducedMotion } from './motion'

type Theme = 'light' | 'dark' | 'system'

// index.html applies the stored theme before the page paints; this reads back what it chose.
function currentTheme(): Theme {
  const theme = document.documentElement.dataset.theme
  return theme === 'light' || theme === 'dark' ? theme : 'system'
}

const themes: { value: Theme; label: string }[] = [
  { value: 'light', label: 'Light' },
  { value: 'dark', label: 'Dark' },
  { value: 'system', label: 'System' },
]

export default function ThemeSwitch() {
  const [theme, setTheme] = useState(currentTheme)

  function choose(next: Theme) {
    const apply = () => {
      document.documentElement.dataset.theme = next
      try {
        localStorage.setItem('homestat-theme', next)
      } catch {
        // Storage refused: the choice lasts until the page is reloaded.
      }
      flushSync(() => setTheme(next))
    }
    if (document.startViewTransition && !reducedMotion()) document.startViewTransition(apply)
    else apply()
  }

  return (
    <div role="radiogroup" aria-label="Theme" className="relative flex gap-0.5 rounded-lg bg-sunk p-0.5 text-xs text-muted">
      {themes.map(({ value, label }) => (
        <label
          key={value}
          className={`relative flex flex-1 cursor-pointer items-center justify-center gap-1.5 rounded-md px-2.5 py-1 has-focus-visible:outline-2 has-focus-visible:outline-ink ${
            theme === value ? 'text-ink' : 'hover:text-ink'
          }`}
        >
          {theme === value && <span aria-hidden className="absolute inset-0 rounded-md bg-raised shadow-sm" />}
          {/* Covers the whole option, so a click anywhere on it lands on the radio itself. */}
          <input
            type="radio"
            name="theme"
            value={value}
            checked={theme === value}
            onChange={() => choose(value)}
            className="absolute inset-0 cursor-pointer appearance-none rounded-md outline-none"
          />
          <span className="pointer-events-none relative">{label}</span>
        </label>
      ))}
    </div>
  )
}
