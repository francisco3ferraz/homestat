import { useState, type PointerEvent } from 'react'
import type { PeriodFigures, PeriodPoint } from '../../api/client'
import { niceTicks, tooltipPosition } from '../../components/chart'
import { formatValue } from '../../lib/units'
import { looks } from './looks'
import type { Measure } from './measure'
import { monthName, periodName, type PeriodKind } from './periods'
import Swatch from './Swatch'

const width = 720
const height = 220
const margin = { top: 10, right: 12, bottom: 24, left: 44 }
const plotWidth = width - margin.left - margin.right
const plotHeight = height - margin.top - margin.bottom

const byDay = { point: 'day', heading: 'Day', tick: String, row: String, title: (position: number) => `Day ${position}` }
const byMonth = {
  point: 'month',
  heading: 'Month',
  tick: (position: number) => monthName(position, 'short'),
  row: (position: number) => monthName(position),
  title: (position: number) => monthName(position),
}

/** What a point stands for in each kind of Period, and which positions besides the last are labelled along the chart. */
const axes = {
  months: { ...byDay, caption: 'each day, by day of the month', ticks: [1, 5, 10, 15, 20, 25] },
  seasons: { ...byDay, caption: 'each day, by day of the Season', ticks: [1, 15, 30, 45, 60, 75] },
  years: { ...byMonth, caption: 'each month', ticks: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11] },
}

/**
 * One Room's Periods laid over each other from their starts, with a point per day, or per month of a year.
 * @param domain The lowest and highest value drawn, the same for every Room, so Rooms can be compared by eye too.
 */
export default function ComparisonChart({
  periods,
  kind,
  measure: { yesNo, unit, averageOf },
  domain: [lo, hi],
}: {
  periods: PeriodFigures[]
  kind: PeriodKind
  measure: Measure
  domain: [number, number]
}) {
  const [hovered, setHovered] = useState<number>()
  const axis = axes[kind]
  const length = Math.max(...periods.map((p) => p.length))
  const x = (position: number) => margin.left + ((position - 1) / (length - 1)) * plotWidth
  const y = (value: number) => margin.top + plotHeight - ((value - lo) / (hi - lo)) * plotHeight
  const at = (point: PeriodPoint) => `translate(${x(point.position)} ${y(point.average)})`
  const pointOn = (period: PeriodFigures, position: number) => period.points.find((p) => p.position === position)
  const describe = (period: PeriodFigures, position: number) => {
    if (position > period.length) return `only ${period.length} days`
    if (position > period.completed) return 'not over yet'
    const point = pointOn(period, position)
    return point ? formatValue(point.average, unit) : 'no Readings'
  }

  function hover(event: PointerEvent<SVGSVGElement>) {
    const rect = event.currentTarget.getBoundingClientRect()
    const along = (((event.clientX - rect.left) / rect.width) * width - margin.left) / plotWidth
    setHovered(1 + Math.round(Math.min(Math.max(along, 0), 1) * (length - 1)))
  }

  return (
    // On a phone the chart scrolls sideways rather than shrink until its labels can't be read.
    <figure className="overflow-x-auto px-5 pt-4 pb-3">
      <figcaption className="mb-1 text-xs text-muted">
        {averageOf} {axis.caption}
      </figcaption>
      <div className="relative min-w-lg">
        <svg
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={`${averageOf} each ${axis.point} in ${periods.map((p) => periodName(p.period)).join(', ')}.`}
          className="block h-auto w-full text-[11px] tabular-nums"
          onPointerMove={hover}
          onPointerLeave={() => setHovered(undefined)}
        >
          {niceTicks(lo, hi).map((v) => (
            <g key={v}>
              <line className="stroke-line" x1={margin.left} x2={width - margin.right} y1={y(v)} y2={y(v)} />
              <text className="fill-muted" x={margin.left - 6} y={y(v)} textAnchor="end" dominantBaseline="middle">
                {v.toLocaleString(undefined, { maximumFractionDigits: 2 }) + (yesNo ? '%' : '')}
              </text>
            </g>
          ))}
          {[...axis.ticks, length].map((position) => (
            <text key={position} className="fill-muted" x={x(position)} y={height - 6} textAnchor="middle">
              {axis.tick(position)}
            </text>
          ))}
          {hovered !== undefined && (
            <line className="stroke-muted" x1={x(hovered)} x2={x(hovered)} y1={margin.top} y2={margin.top + plotHeight} />
          )}
          {/* The latest Period is drawn last, over the others. */}
          {periods
            .map((period, i) => {
              const { stroke, fill, dashes, marker } = looks[i]
              const hoveredPoint = hovered !== undefined && pointOn(period, hovered)
              return (
                <g key={period.period}>
                  {stretches(period.points).map((stretch) =>
                    stretch.length === 1 ? (
                      <path key={stretch[0].position} className={fill} d={marker} transform={at(stretch[0])} />
                    ) : (
                      <polyline
                        key={stretch[0].position}
                        className={`fill-none ${stroke}`}
                        strokeWidth={1.75}
                        strokeLinejoin="round"
                        strokeLinecap="round"
                        strokeDasharray={dashes}
                        points={stretch.map((p) => `${x(p.position)},${y(p.average)}`).join(' ')}
                      />
                    ),
                  )}
                  {hoveredPoint && <path className={fill} d={marker} transform={`${at(hoveredPoint)} scale(1.3)`} />}
                </g>
              )
            })
            .reverse()}
        </svg>
        {hovered !== undefined && (
          <div
            role="tooltip"
            className="pointer-events-none absolute top-2 z-10 rounded-md border border-line bg-card px-2.5 py-1.5 text-xs whitespace-nowrap shadow-sm"
            style={tooltipPosition(x(hovered) / width)}
          >
            <p className="mb-1 text-muted">{axis.title(hovered)}</p>
            <ul className="grid gap-0.5 tabular-nums">
              {periods.map((period, i) => (
                <li key={period.period} className="flex items-center gap-2">
                  <Swatch index={i} />
                  <span>{periodName(period.period)}</span>
                  <strong className="ml-auto pl-3 font-medium">{describe(period, hovered)}</strong>
                </li>
              ))}
            </ul>
          </div>
        )}
      </div>
      <details className="mt-1 text-xs">
        <summary className="cursor-pointer text-muted hover:text-ink">Show as table</summary>
        <div className="mt-2 max-h-64 overflow-auto">
          <table aria-label={`${averageOf} each ${axis.point}`} className="w-full tabular-nums">
            <thead className="text-left text-muted">
              <tr>
                <th className="py-1 pr-4 font-normal">{axis.heading}</th>
                {periods.map((period, i) => (
                  <th key={period.period} className="py-1 pr-4 font-normal">
                    <Swatch index={i} /> {periodName(period.period)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {Array.from({ length }, (_, i) => i + 1).map((position) => (
                <tr key={position} className="border-t border-line">
                  <th scope="row" className="py-1 pr-4 text-left font-normal">
                    {axis.row(position)}
                  </th>
                  {periods.map((period) => (
                    <td key={period.period} className="py-1 pr-4">
                      {describe(period, position)}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </details>
    </figure>
  )
}

// The points in a row with Readings, so a day or month without any leaves a gap rather than a line drawn across it.
function stretches(points: PeriodPoint[]) {
  const found: PeriodPoint[][] = []
  for (const point of points) {
    const last = found.at(-1)
    if (last?.at(-1)!.position === point.position - 1) last!.push(point)
    else found.push([point])
  }
  return found
}
