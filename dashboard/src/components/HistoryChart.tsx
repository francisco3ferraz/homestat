import { useState, type PointerEvent } from 'react'
import type { MetricKind, ReadingHistory } from '../api/client'

const width = 600
const height = 200
const margin = { top: 10, right: 12, bottom: 24, left: 44 }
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
  shaded?: Shaded
}

/** A rule's threshold, drawn as a line across the chart. */
export type Threshold = { value: number; label: string }

/** A stretch of time to pick out behind the line, described for screen readers by its label. */
export type Shaded = { start: number; end: number; label: string }

/** One position on the chart: a Reading, or an hour's summary plotted at the middle of the hour. */
type Point = { t: number; value: number; min: number; max: number; start: number }

/** A stretch of time when a yes/no Metric was yes, with the share of it that was (below 1 only for an hour's summary). */
type YesPeriod = { start: number; end: number; share: number }

export default function HistoryChart({ history, from, to, kind, unit, intervalSeconds, thresholds, shaded }: Props) {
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

  if (points.length === 0)
    return <p className="grid h-36 place-items-center rounded-lg bg-sunk text-sm text-muted">No Readings in this range.</p>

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
  const x = (t: number) => margin.left + ((Math.min(Math.max(t, from), to) - from) / (to - from)) * plotWidth
  const y = (v: number) => margin.top + plotHeight - ((v - lo) / (hi - lo)) * plotHeight
  const yTicks = boolean ? [] : niceTicks(lo, hi)
  const xTicks = Array.from({ length: 5 }, (_, i) => from + ((to - from) * i) / 4)
  const formatAxisTime = (t: number) =>
    to - from <= 24 * hour
      ? new Date(t).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' })
      : new Date(t).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })
  const formatNumber = (v: number) => v.toLocaleString(undefined, { maximumFractionDigits: 2 })
  const formatValue = (v: number) => {
    if (!boolean) return `${formatNumber(v)}${unit ? ` ${unit}` : ''}`
    return hourly ? `${Math.round(v * 100)}% yes` : v === 1 ? 'Yes' : 'No'
  }
  const describeTime = (p: Point) =>
    hourly
      ? `Hour from ${new Date(p.start).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })}`
      : new Date(p.t).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' })
  const describeValue = (p: Point) =>
    hourly && !boolean ? `avg ${formatValue(p.value)} (min ${formatValue(p.min)}, max ${formatValue(p.max)})` : formatValue(p.value)

  const line = (segment: Point[]) => segment.map((p, i) => `${i === 0 ? 'M' : 'L'}${x(p.t)},${y(p.value)}`).join('')
  const band = (segment: Point[]) =>
    `M${segment.map((p) => `${x(p.t)},${y(p.max)}`).join('L')}L${[...segment]
      .reverse()
      .map((p) => `${x(p.t)},${y(p.min)}`)
      .join('L')}Z`
  const periods = boolean ? yesPeriods(segments, hourly, intervalSeconds) : []

  function hover(event: PointerEvent<SVGSVGElement>) {
    const rect = event.currentTarget.getBoundingClientRect()
    const t = from + (((event.clientX - rect.left) / rect.width) * width - margin.left) * ((to - from) / plotWidth)
    let nearest = points[0]
    for (const p of points) if (Math.abs(p.t - t) < Math.abs(nearest.t - t)) nearest = p
    setHovered(nearest)
  }

  const summary = boolean
    ? hourly
      ? 'Hourly min / avg / max: each hour with any yes, darker the more of it was yes'
      : 'Periods of yes, by the Device’s clock'
    : hourly
      ? 'Hourly min / avg / max'
      : 'Each Reading, by the Device’s clock'
  const label = `${summary}. ${points.length} ${hourly ? 'hours' : 'Readings'}.${
    lines.length > 0 ? ` Alert thresholds: ${lines.map((l) => formatValue(l.value)).join(', ')}.` : ''
  }${shaded ? ` ${shaded.label}.` : ''}`

  return (
    <figure>
      <figcaption className="mb-1 text-xs text-muted">{summary}</figcaption>
      <div className="relative">
        <svg
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={label}
          className="block h-auto w-full text-[11px] tabular-nums"
          onPointerMove={hover}
          onPointerLeave={() => setHovered(undefined)}
        >
          {yTicks.map((v) => (
            <g key={v}>
              <line className="stroke-line" x1={margin.left} x2={width - margin.right} y1={y(v)} y2={y(v)} />
              <text className="fill-muted" x={margin.left - 6} y={y(v)} textAnchor="end" dominantBaseline="middle">
                {formatNumber(v)}
              </text>
            </g>
          ))}
          {boolean && (
            <>
              <line className="stroke-line" x1={margin.left} x2={width - margin.right} y1={y(0)} y2={y(0)} />
              <text className="fill-muted" x={margin.left - 6} y={y(1)} textAnchor="end" dominantBaseline="hanging">
                Yes
              </text>
              <text className="fill-muted" x={margin.left - 6} y={y(0)} textAnchor="end">
                No
              </text>
            </>
          )}
          {xTicks.map((t, i) => (
            <text key={t} className="fill-muted" x={x(t)} y={height - 6} textAnchor={i === 0 ? 'start' : i === 4 ? 'end' : 'middle'}>
              {formatAxisTime(t)}
            </text>
          ))}
          {shaded && (
            <rect
              className="fill-fire opacity-10"
              x={x(shaded.start)}
              y={margin.top}
              width={Math.max(x(shaded.end) - x(shaded.start), 1)}
              height={plotHeight}
            />
          )}
          {periods.map((p) => (
            <rect
              key={p.start}
              className="fill-chart"
              x={x(p.start)}
              y={y(1)}
              width={Math.max(x(p.end) - x(p.start), 1)}
              height={y(0) - y(1)}
              opacity={0.15 + 0.4 * p.share}
            />
          ))}
          {!boolean && hourly && segments.map((s) => <path key={s[0].t} className="fill-chart opacity-15" d={band(s)} />)}
          {!boolean &&
            segments.map((s) =>
              s.length === 1 ? (
                <circle key={s[0].t} className="fill-chart" cx={x(s[0].t)} cy={y(s[0].value)} r={2.5} />
              ) : (
                <path
                  key={s[0].t}
                  className="fill-none stroke-chart"
                  strokeWidth={1.5}
                  strokeLinejoin="round"
                  strokeLinecap="round"
                  d={line(s)}
                />
              ),
            )}
          {lines.map((l) => (
            <g key={`${l.label}/${l.value}`} className="fill-fire stroke-fire">
              <line x1={margin.left} x2={width - margin.right} y1={y(l.value)} y2={y(l.value)} strokeDasharray="5 4" />
              <text x={width - margin.right - 4} y={y(l.value) - 4} textAnchor="end" stroke="none">
                {l.label}
              </text>
            </g>
          ))}
          {hovered && (
            <g>
              <line className="stroke-muted" x1={x(hovered.t)} x2={x(hovered.t)} y1={margin.top} y2={margin.top + plotHeight} />
              <circle className="fill-chart stroke-card" strokeWidth={2} cx={x(hovered.t)} cy={y(hovered.value)} r={4} />
            </g>
          )}
        </svg>
        {hovered && (
          <div
            className="pointer-events-none absolute top-2 flex flex-col rounded-md border border-line bg-card px-2 py-1 text-xs whitespace-nowrap shadow-sm"
            style={tooltipPosition(x(hovered.t) / width)}
          >
            <strong className="font-medium">{describeValue(hovered)}</strong>
            <span className="text-muted">{describeTime(hovered)}</span>
          </div>
        )}
      </div>
      <details className="mt-1 text-xs" onToggle={(e) => setTableOpen(e.currentTarget.open)}>
        <summary className="cursor-pointer text-muted hover:text-ink">Show as table</summary>
        {tableOpen && (
          <div className="mt-2 max-h-64 overflow-y-auto">
            <table className="w-full tabular-nums">
              <thead className="text-left text-muted">
                <tr>
                  <th className="py-1 pr-4 font-normal">{hourly ? 'Hour' : 'Time'}</th>
                  <th className="py-1 font-normal">{hourly && !boolean ? 'Average (min, max)' : 'Value'}</th>
                </tr>
              </thead>
              <tbody>
                {points.map((p, i) => (
                  <tr key={i} className="border-t border-line">
                    <td className="py-1 pr-4">{describeTime(p)}</td>
                    <td className="py-1">{describeValue(p)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </details>
    </figure>
  )
}

// A raw yes lasts until the next Reading, or, for the last one before a gap, one interval. An hour's summary is a
// period of yes when any of its Readings was yes.
function yesPeriods(segments: Point[][], hourly: boolean, intervalSeconds: number): YesPeriod[] {
  if (hourly) return segments.flat().flatMap((p) => (p.max > 0 ? [{ start: p.start, end: p.start + hour, share: p.value }] : []))
  const periods: YesPeriod[] = []
  for (const segment of segments) {
    segment.forEach((p, i) => {
      if (p.value !== 1) return
      const end = segment[i + 1]?.t ?? p.t + intervalSeconds * 1000
      const last = periods.at(-1)
      if (last && last.end === p.t) last.end = end
      else periods.push({ start: p.t, end, share: 1 })
    })
  }
  return periods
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
