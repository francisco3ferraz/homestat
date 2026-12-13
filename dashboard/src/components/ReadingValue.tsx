import { useLayoutEffect, useRef } from 'react'
import type { Reading } from '../api/client'
import { ease, reducedMotion } from '../lib/motion'
import { formatValue } from '../lib/units'

/** The latest Reading's value, which flashes softly in place when a new Reading arrives. */
export default function ReadingValue({ reading, unit, held }: { reading: Reading | undefined; unit: string | null; held?: boolean }) {
  const ref = useRef<HTMLSpanElement>(null)
  const receivedAt = reading?.receivedAt
  const shown = useRef(receivedAt)

  useLayoutEffect(() => {
    if (shown.current === receivedAt) return
    shown.current = receivedAt
    if (!reducedMotion()) ref.current?.animate([{ opacity: 0.3 }, { opacity: 1 }], { duration: 350, easing: ease })
  }, [receivedAt])

  const text = reading === undefined ? '—' : formatValue(reading.value, unit)
  return (
    <span ref={ref}>
      {held ? (
        <>
          <s>{text}</s>
          <span className="sr-only"> (held)</span>
        </>
      ) : (
        text
      )}
    </span>
  )
}
