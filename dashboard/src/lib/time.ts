import { useEffect, useState } from 'react'

/** The current time, moving on every half minute or as often as asked, for text such as "5 min ago" that goes stale as it sits. */
export function useNow(everyMs = 30_000) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), everyMs)
    return () => clearInterval(timer)
  }, [everyMs])
  return now
}

/** A length of time in its largest units, such as "45 s", "5 min", "1 h 30 min" or "2 d 3 h". */
export function formatDuration(seconds: number) {
  const units: [string, number][] = [
    ['d', 86_400],
    ['h', 3_600],
    ['min', 60],
    ['s', 1],
  ]
  const parts: string[] = []
  let left = Math.round(seconds)
  for (const [name, size] of units) {
    const count = Math.floor(left / size)
    left -= count * size
    if (count > 0 && parts.length < 2) parts.push(`${count} ${name}`)
    else if (parts.length > 0) break
  }
  return parts.length === 0 ? '0 s' : parts.join(' ')
}

/** A moment as a date and time, such as "13 Dec 2026, 09:30". */
export function formatTime(time: string | number) {
  return new Date(time).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
}

/** How long ago a time was, roughly, such as "just now", "5 min ago" or "3 d ago". */
export function timeAgo(time: string, now: number) {
  const minutes = Math.round((now - Date.parse(time)) / 60_000)
  if (minutes < 1) return 'just now'
  if (minutes < 60) return `${minutes} min ago`
  if (minutes < 60 * 24) return `${Math.round(minutes / 60)} h ago`
  return `${Math.round(minutes / (60 * 24))} d ago`
}
