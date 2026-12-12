import { useEffect, useState } from 'react'

/** The current time, moving on every half minute, for text such as "5 min ago" that goes stale as it sits. */
export function useNow() {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 30_000)
    return () => clearInterval(timer)
  }, [])
  return now
}

/** How long ago a time was, roughly, such as "just now", "5 min ago" or "3 d ago". */
export function timeAgo(time: string, now: number) {
  const minutes = Math.round((now - Date.parse(time)) / 60_000)
  if (minutes < 1) return 'just now'
  if (minutes < 60) return `${minutes} min ago`
  if (minutes < 60 * 24) return `${Math.round(minutes / 60)} h ago`
  return `${Math.round(minutes / (60 * 24))} d ago`
}
