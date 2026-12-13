import { useState, type KeyboardEvent } from 'react'
import type { Device, Metric } from '../../api/client'
import { field } from '../../components/fields'
import PageHeading from '../../components/PageHeading'
import { useHomeData } from '../../home/context'

/** Every Metric with how many Devices report it, its display name edited in place. */
export default function Metrics() {
  const { metrics, devices, conflicts, error } = useHomeData()

  return (
    <>
      <PageHeading
        title="Metrics"
        note="Each Metric means the same everywhere in the home. The first Device to announce it sets its unit; you can rename it."
      />
      {metrics === undefined || devices === undefined || conflicts === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : (
        <section aria-label="Metrics" className="overflow-hidden rounded-2xl border border-line">
          {metrics.length === 0 ? (
            <p className="px-5 py-4 text-sm text-muted">No Metrics yet. They appear when Devices announce them.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="text-left text-xs text-muted">
                  <tr>
                    <th className="px-5 py-2 font-normal">Key</th>
                    <th className="px-5 py-2 font-normal">Display name</th>
                    <th className="px-5 py-2 font-normal">Unit</th>
                    <th className="px-5 py-2 font-normal">Kind</th>
                    <th className="px-5 py-2 font-normal">Reported by</th>
                  </tr>
                </thead>
                <tbody>
                  {metrics.map((metric) => {
                    const reporting = devices.filter((d) => reports(d, metric.key)).length
                    const conflicted = conflicts.filter((c) => c.metric === metric.key).length
                    return (
                      <tr key={metric.key} className="border-t border-line">
                        <td className="px-5 py-2.5 font-mono text-muted">{metric.key}</td>
                        <td className="px-5 py-2">
                          {/* Keyed by name so a rename from elsewhere replaces what the field shows. */}
                          <NameField key={metric.name} metric={metric} />
                        </td>
                        <td className="px-5 py-2.5">{metric.kind === 'numeric' && metric.unit ? metric.unit : '—'}</td>
                        <td className="px-5 py-2.5">{metric.kind === 'boolean' ? 'yes / no' : 'number'}</td>
                        <td className="px-5 py-2.5 whitespace-nowrap">
                          {reporting === 1 ? '1 Device' : `${reporting} Devices`}
                          {conflicted > 0 && (
                            <span className="ml-3 inline-flex items-center gap-1.5 text-xs text-pend">
                              <span aria-hidden className="size-1.5 rounded-full bg-pend" />
                              {conflicted === 1 ? 'Metric Conflict' : `${conflicted} Metric Conflicts`}
                            </span>
                          )}
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
    </>
  )
}

function reports(device: Device, metric: string) {
  return device.sensors.some((s) => s.metrics.some((m) => m.key === metric))
}

// Saved when the field is left or on Enter; Escape puts the name back. Emptied, it goes back to the name its first
// Device announced.
function NameField({ metric }: { metric: Metric }) {
  const { renameMetric } = useHomeData()
  const [name, setName] = useState(metric.name)

  async function save() {
    const wanted = name.trim() === '' ? metric.defaultName : name.trim()
    setName(wanted)
    if (wanted !== metric.name && !(await renameMetric(metric.key, name.trim()))) setName(metric.name)
  }

  function finishOnKey(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'Enter') event.currentTarget.blur()
    if (event.key === 'Escape') setName(metric.name)
  }

  return (
    <input
      aria-label={`Display name of ${metric.key}`}
      value={name}
      placeholder={metric.defaultName}
      onChange={(e) => setName(e.target.value)}
      onBlur={save}
      onKeyDown={finishOnKey}
      className={`${field} w-48`}
    />
  )
}
