import { useState, type FormEvent } from 'react'
import type { Metric } from './api/client'
import { describeUnit } from './units'
import type { Home } from './useHome'

type Props = {
  metrics: Metric[]
  home: Home
}

export default function Metrics({ metrics, home }: Props) {
  return (
    <section aria-labelledby="metrics-heading">
      <h1 id="metrics-heading">Metrics</h1>
      <p className="hint">
        Each Metric means the same everywhere in the home. The first Device to announce it sets its unit; you can rename
        it.
      </p>
      {metrics.length === 0 ? (
        <p>No Metrics yet. They appear when Devices announce them.</p>
      ) : (
        <ul className="metric-list">
          {metrics.map((metric) => (
            <MetricItem key={metric.key} metric={metric} home={home} />
          ))}
        </ul>
      )}
    </section>
  )
}

function MetricItem({ metric, home }: { metric: Metric; home: Home }) {
  const [renaming, setRenaming] = useState(false)

  async function rename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (await home.renameMetric(metric.key, new FormData(event.currentTarget).get('name') as string)) setRenaming(false)
  }

  return (
    <li className="metric" aria-label={metric.name}>
      {renaming ? (
        <form className="inline-form" onSubmit={rename}>
          <input
            name="name"
            aria-label="Metric name"
            defaultValue={metric.name}
            placeholder={metric.defaultName}
            autoFocus
          />
          <button type="submit">Save</button>
          <button type="button" onClick={() => setRenaming(false)}>
            Cancel
          </button>
        </form>
      ) : (
        <>
          <span className="metric-name">{metric.name}</span>
          <span className="meta">
            <code>{metric.key}</code> · {describeUnit(metric.unit, metric.kind)}
          </span>
          <button type="button" onClick={() => setRenaming(true)}>
            Rename
          </button>
        </>
      )}
    </li>
  )
}
