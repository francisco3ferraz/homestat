import type { ReactNode } from 'react'

/** A view's title, with an optional line under it saying what the view is for and an action at the row's end. */
export default function PageHeading({ title, note, action }: { title: string; note?: ReactNode; action?: ReactNode }) {
  if (note === undefined && action === undefined) return <h1 className="mb-8 text-2xl font-semibold tracking-tight">{title}</h1>
  return (
    <div className="mb-8 flex flex-wrap items-end justify-between gap-3">
      <div className="min-w-0">
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        {note && <p className="mt-1 max-w-2xl text-sm text-muted">{note}</p>}
      </div>
      {action}
    </div>
  )
}
