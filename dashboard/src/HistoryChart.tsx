import { useState, type PointerEvent } from 'react'
import type { MetricKind, ReadingHistory } from './api/client'

const width = 720
const height = 260
const margin = { top: 12, right: 16, bottom: 28, left: 52 }
const plotWidth = width - margin.left - margin.right
const plotHeight = height - margin.top - margin.bottom
const hour = 3_600_000

type Props = {
  history: ReadingHistory
  from: number
  to: number
  kind: MetricKind
  unit: string
  intervalSeconds: number
  thresholds: Threshold[]
}

/** A rule's threshold, drawn as a line across the chart. */
export type Threshold = { value: number; label: string }

/** One position on the chart: a Reading, or an hour's summary plotted at the middle of the hour. */
type Point = { t: number; value: number; min: number; max: number; start: number }

export default function HistoryChart({ history, from, to, kind, unit, intervalSeconds, thresholds }: Props) {
  const [hovered, setHovered] = useState<Point>()
  const [tableOpen, setTableOpen] = useState(false)
  const hourly = history.resolution === 'hourly'
  const boolean = kind === 'boolean'

  const points: Point[] = hourly
    ? history.hours.map((h) => {
        const start = Date.parse(h.hour)
        return { t: start + hour / 2, value: h.avg, min: h.min, max: h.max, start }
      })
    : history.readings.map((r) => {
        const value = typeof r.value === 'boolean' ? Number(r.value) : r.value
        const t = Date.parse(r.time)
        return { t, value, min: value, max: value, start: t }
      })

  if (points.length === 0) return <p className="hint">No Readings in this range.</p>

  // A Device that stopped reporting leaves a gap rather than a line drawn across the silence.
  const longestGap = hourly ? 1.5 * hour : 3 * intervalSeconds * 1000
  const segments: Point[][] = []
  for (const p of points) {
    const last = segments.at(-1)
    if (last && p.t - last.at(-1)!.t <= longestGap) last.push(p)
    else segments.push([p])
  }

  // A yes/no rule has no line to draw: its condition is the whole of either value.
  const lines = boolean ? [] : thresholds
  const [lo, hi] = boolean ? [0, 1] : valueDomain(points, lines)
  const x = (t: number) => margin.left + ((t - from) / (to - from)) * plotWidth
  const y = (v: number) => margin.top + plotHeight - ((v - lo) / (hi - lo)) * plotHeight
  const yTicks = boolean ? [0, 0.5, 1].filter((v) => hourly || v !== 0.5) : niceTicks(lo, hi)
  const xTicks = Array.from({ length: 5 }, (_, i) => from + ((to - from) * i) / 4)
  const formatAxisTime = (t: number) =>
    to - from <= 24 * hour
      ? new Date(t).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' })
      : new Date(t).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })
  // An axis label leaves out the unit and "yes" that a value in the tooltip or table spells out.
  const formatAxisValue = (v: number) => {
    if (!boolean) return v.toLocaleString(undefined, { maximumFractionDigits: 2 })
    return hourly ? `${Math.round(v * 100)}%` : v === 1 ? 'Yes' : 'No'
  }
  const formatValue = (v: number) =>
    boolean ? `${formatAxisValue(v)}${hourly ? ' yes' : ''}` : `${formatAxisValue(v)}${unit ? ` ${unit}` : ''}`
  const describeTime = (p: Point) =>
    hourly
      ? `Hour from ${new Date(p.start).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })}`
      : new Date(p.t).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' })
  const describeValue = (p: Point) =>
    hourly && !boolean ? `avg ${formatValue(p.value)} (min ${formatValue(p.min)}, max ${formatValue(p.max)})` : formatValue(p.value)

  const line = (segment: Point[]) =>
    segment
      .map((p, i) => {
        if (i === 0) return `M${x(p.t)},${y(p.value)}`
        // A yes/no Reading holds until the next one, so it steps rather than slopes.
        return boolean && !hourly ? `H${x(p.t)}V${y(p.value)}` : `L${x(p.t)},${y(p.value)}`
      })
      .join('')
  const band = (segment: Point[]) =>
    `M${segment.map((p) => `${x(p.t)},${y(p.max)}`).join('L')}L${[...segment]
      .reverse()
      .map((p) => `${x(p.t)},${y(p.min)}`)
      .join('L')}Z`

  function hover(event: PointerEvent<SVGSVGElement>) {
    const rect = event.currentTarget.getBoundingClientRect()
    const t = from + (((event.clientX - rect.left) / rect.width) * width - margin.left) * ((to - from) / plotWidth)
    let nearest = points[0]
    for (const p of points) if (Math.abs(p.t - t) < Math.abs(nearest.t - t)) nearest = p
    setHovered(nearest)
  }

  const summary = hourly
    ? boolean
      ? 'Share of Readings that were yes, by hour'
      : 'Hourly average, with the band from minimum to maximum'
    : 'Each Reading, by the Device’s clock'
  const label = `${summary}. ${points.length} ${hourly ? 'hours' : 'Readings'}.${
    lines.length > 0 ? ` Alert thresholds: ${lines.map((l) => formatValue(l.value)).join(', ')}.` : ''
  }`

  return (
    <figure className="chart">
      <figcaption className="hint">{summary}</figcaption>
      <div className="chart-plot">
        <svg
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={label}
          onPointerMove={hover}
          onPointerLeave={() => setHovered(undefined)}
        >
          {yTicks.map((v) => (
            <g key={v}>
              <line className="grid" x1={margin.left} x2={width - margin.right} y1={y(v)} y2={y(v)} />
              <text className="axis" x={margin.left - 8} y={y(v)} textAnchor="end" dominantBaseline="middle">
                {formatAxisValue(v)}
              </text>
            </g>
          ))}
          {xTicks.map((t, i) => (
            <text key={t} className="axis" x={x(t)} y={height - 8} textAnchor={i === 0 ? 'start' : i === 4 ? 'end' : 'middle'}>
              {formatAxisTime(t)}
            </text>
          ))}
          {lines.map((l) => (
            <g key={`${l.label}/${l.value}`} className="threshold">
              <line x1={margin.left} x2={width - margin.right} y1={y(l.value)} y2={y(l.value)} />
              <text x={width - margin.right - 4} y={y(l.value) - 4} textAnchor="end">
                {l.label}
              </text>
            </g>
          ))}
          {hourly && !boolean && segments.map((s) => <path key={s[0].t} className="band" d={band(s)} />)}
          {segments.map((s) =>
            s.length === 1 ? (
              <circle key={s[0].t} className="dot" cx={x(s[0].t)} cy={y(s[0].value)} r={3} />
            ) : (
              <path key={s[0].t} className="line" d={line(s)} />
            ),
          )}
          {hovered && (
            <g>
              <line className="crosshair" x1={x(hovered.t)} x2={x(hovered.t)} y1={margin.top} y2={margin.top + plotHeight} />
              <circle className="dot hovered" cx={x(hovered.t)} cy={y(hovered.value)} r={4} />
            </g>
          )}
        </svg>
        {hovered && (
          <div className="tooltip" style={tooltipPosition(x(hovered.t) / width)}>
            <strong>{describeValue(hovered)}</strong>
            <span>{describeTime(hovered)}</span>
          </div>
        )}
      </div>
      <details onToggle={(e) => setTableOpen(e.currentTarget.open)}>
        <summary>Show as table</summary>
        {tableOpen && (
          <table>
            <thead>
              <tr>
                <th>{hourly ? 'Hour' : 'Time'}</th>
                <th>{hourly && !boolean ? 'Average (min, max)' : 'Value'}</th>
              </tr>
            </thead>
            <tbody>
              {points.map((p, i) => (
                <tr key={i}>
                  <td>{describeTime(p)}</td>
                  <td>{describeValue(p)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </details>
    </figure>
  )
}

// Near either edge the tooltip hangs inward, so it never runs off the chart.
function tooltipPosition(at: number) {
  const shift = at < 0.25 ? 0 : at > 0.75 ? -100 : -50
  return { left: `${at * 100}%`, transform: `translateX(${shift}%)` }
}

// Wide enough for every value and threshold, so a line the Readings never came near still shows how far off it is.
function valueDomain(points: Point[], thresholds: Threshold[]): [number, number] {
  const lo = Math.min(...points.map((p) => p.min), ...thresholds.map((t) => t.value))
  const hi = Math.max(...points.map((p) => p.max), ...thresholds.map((t) => t.value))
  if (lo === hi) return [lo - 1, hi + 1]
  const pad = (hi - lo) * 0.1
  return [lo - pad, hi + pad]
}

// Round-numbered ticks (steps of 1, 2 or 5 times a power of ten) inside the domain.
function niceTicks(lo: number, hi: number) {
  const rough = (hi - lo) / 4
  const power = 10 ** Math.floor(Math.log10(rough))
  const step = [1, 2, 5, 10].map((m) => m * power).find((s) => s >= rough)!
  const ticks = []
  for (let v = Math.ceil(lo / step) * step; v <= hi; v += step) ticks.push(Number(v.toFixed(10)))
  return ticks
}
