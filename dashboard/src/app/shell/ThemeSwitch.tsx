import { useState } from 'react'
import { flushSync } from 'react-dom'
import Glyph from '../../components/Glyph'
import { Highlight } from '../../components/Highlight'
import { reducedMotion } from '../../lib/motion'

type Theme = 'light' | 'dark' | 'system'

// index.html applies the stored theme before the page paints; this reads back what it chose.
function currentTheme(): Theme {
  const theme = document.documentElement.dataset.theme
  return theme === 'light' || theme === 'dark' ? theme : 'system'
}

const themes: { value: Theme; label: string; icon: string }[] = [
  {
    value: 'light',
    label: 'Light',
    icon: 'M12 3v1m0 16v1m9-9h-1M4 12H3m15.36 6.36-.7-.7M6.34 6.34l-.7-.7m12.72 0-.7.7M6.34 17.66l-.7.7M16 12a4 4 0 1 1-8 0 4 4 0 0 1 8 0',
  },
  { value: 'dark', label: 'Dark', icon: 'M20.35 15.35A9 9 0 0 1 8.65 3.65a9 9 0 1 0 11.7 11.7' },
  { value: 'system', label: 'System', icon: 'M4 5h16v11H4zM8 20h8M12 16v4' },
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
    <div
      role="radiogroup"
      aria-label="Theme"
      data-highlight-root
      className="relative flex flex-col gap-0.5 rounded-lg bg-sunk p-0.5 text-xs text-muted lg:flex-row"
    >
      {themes.map(({ value, label, icon }) => (
        <label
          key={value}
          className={`relative flex flex-1 cursor-pointer items-center justify-center gap-1.5 rounded-md py-1.5 lg:py-1 has-focus-visible:outline-2 has-focus-visible:outline-ink ${
            theme === value ? 'text-ink' : 'hover:text-ink'
          }`}
        >
          {theme === value && <Highlight group="theme" className="rounded-md bg-raised shadow-sm" />}
          {/* Covers the whole option, so a click anywhere on it lands on the radio itself. */}
          <input
            type="radio"
            name="theme"
            value={value}
            checked={theme === value}
            onChange={() => choose(value)}
            className="absolute inset-0 cursor-pointer appearance-none rounded-md outline-none"
          />
          <span className="pointer-events-none relative flex items-center">
            <Glyph className="size-4 lg:hidden">
              <path d={icon} />
            </Glyph>
            <span className="sr-only lg:not-sr-only">{label}</span>
          </span>
        </label>
      ))}
    </div>
  )
}
