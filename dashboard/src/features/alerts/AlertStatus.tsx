import type { AlertStatus as Status } from '../../api/client'

const looks: Record<Status, { word: string; dot: string; text: string }> = {
  firing: { word: 'Firing', dot: 'animate-pulse bg-fire', text: 'font-medium text-fire' },
  pending: { word: 'Pending', dot: 'bg-pend', text: 'font-medium text-pend' },
  resolved: { word: 'Resolved', dot: 'bg-off', text: 'text-muted' },
}

/** An Alert's status as a coloured dot and its word. */
export default function AlertStatus({ status }: { status: Status }) {
  const look = looks[status]
  return (
    <span className={`inline-flex items-center gap-1.5 text-xs whitespace-nowrap ${look.text}`}>
      <span aria-hidden className={`size-1.5 rounded-full ${look.dot}`} />
      {look.word}
    </span>
  )
}
