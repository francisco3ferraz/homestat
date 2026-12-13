import { useId, type ReactNode } from 'react'

/** A bordered section of a page under its own heading, with an optional action at the heading's end. */
export default function Panel({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  const headingId = useId()
  return (
    <section aria-labelledby={headingId} className="overflow-hidden rounded-2xl border border-line">
      <header className="flex items-baseline justify-between gap-3 border-b border-line px-5 py-3">
        <h2 id={headingId} className="font-medium">
          {title}
        </h2>
        {action}
      </header>
      {children}
    </section>
  )
}
