import { useId } from 'react'
import { Link } from 'react-router'
import { attentionItems } from '../attention'
import { useHomeData } from '../shell/homeContext'

const dots = { fire: 'bg-fire', pend: 'bg-pend', info: 'bg-ink' }

/** Everything waiting on the Admin, each linking to where it is resolved. A home that needs nothing shows nothing. */
export default function AttentionList() {
  const headingId = useId()
  const items = attentionItems(useHomeData())
  if (items.length === 0) return null

  return (
    <section aria-labelledby={headingId} className="mb-8">
      <h2 id={headingId} className="mb-2 text-sm font-medium">
        Needs your attention
      </h2>
      <ul className="divide-y divide-line overflow-hidden rounded-2xl border border-line">
        {items.map((item) => (
          <li key={item.key}>
            <Link to={item.to} className="group flex items-center gap-3 px-5 py-3 text-sm hover:bg-sunk/60">
              <span aria-hidden className={`size-1.5 shrink-0 rounded-full ${dots[item.tone]}`} />
              <span className="flex-1">{item.text}</span>
              <span aria-hidden className="text-muted group-hover:text-ink">
                →
              </span>
            </Link>
          </li>
        ))}
      </ul>
    </section>
  )
}
