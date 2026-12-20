import { useState, type PointerEvent } from 'react'
import type { DayPoint, PeriodFigures } from '../../api/client'
import { niceTicks, tooltipPosition } from '../../components/chart'
import { formatValue } from '../../lib/units'
import { looks } from './looks'
import { monthName } from './months'
import Swatch from './Swatch'

const width = 720
const height = 220
const margin = { top: 10, right: 12, bottom: 24, left: 44 }
const plotWidth = width - margin.left - margin.right
const plotHeight = height - margin.top - margin.bottom

/**
 * One Room's months laid over each other from their first day, with a point per day.
 * @param domain The lowest and highest value drawn, the same for every Room, so Rooms can be compared by eye too.
 */
export default function ComparisonChart({
  periods,
  unit,
  domain: [lo, hi],
}: {
  periods: PeriodFigures[]
  unit: string | null
  domain: [number, number]
}) {
  const [hovered, setHovered] = useState<number>()
  const days = Math.max(...periods.map((p) => p.length))
  const x = (day: number) => margin.left + ((day - 1) / (days - 1)) * plotWidth
  const y = (value: number) => margin.top + plotHeight - ((value - lo) / (hi - lo)) * plotHeight
  const at = (point: DayPoint) => `translate(${x(point.day)} ${y(point.average)})`
  const pointOn = (period: PeriodFigures, day: number) => period.points.find((p) => p.day === day)
  const describe = (period: PeriodFigures, day: number) => {
    if (day > period.length) return `only ${period.length} days`
    if (day > period.completed) return 'not over yet'
    const point = pointOn(period, day)
    return point ? formatValue(point.average, unit) : 'no Readings'
  }

  function hover(event: PointerEvent<SVGSVGElement>) {
    const rect = event.currentTarget.getBoundingClientRect()
    const along = (((event.clientX - rect.left) / rect.width) * width - margin.left) / plotWidth
    setHovered(1 + Math.round(Math.min(Math.max(along, 0), 1) * (days - 1)))
  }

  return (
    // On a phone the chart scrolls sideways rather than shrink until its labels can't be read.
    <figure className="overflow-x-auto px-5 pt-4 pb-3">
      <figcaption className="mb-1 text-xs text-muted">Average of each day, by day of the month</figcaption>
      <div className="relative min-w-lg">
        <svg
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={`Average of each day in ${periods.map((p) => monthName(p.period)).join(', ')}.`}
          className="block h-auto w-full text-[11px] tabular-nums"
          onPointerMove={hover}
          onPointerLeave={() => setHovered(undefined)}
        >
          {niceTicks(lo, hi).map((v) => (
            <g key={v}>
              <line className="stroke-line" x1={margin.left} x2={width - margin.right} y1={y(v)} y2={y(v)} />
              <text className="fill-muted" x={margin.left - 6} y={y(v)} textAnchor="end" dominantBaseline="middle">
                {v.toLocaleString(undefined, { maximumFractionDigits: 2 })}
              </text>
            </g>
          ))}
          {[1, 5, 10, 15, 20, 25, days].map((day) => (
            <text key={day} className="fill-muted" x={x(day)} y={height - 6} textAnchor="middle">
              {day}
            </text>
          ))}
          {hovered !== undefined && (
            <line className="stroke-muted" x1={x(hovered)} x2={x(hovered)} y1={margin.top} y2={margin.top + plotHeight} />
          )}
          {/* The latest month is drawn last, over the others. */}
          {periods
            .map((period, i) => {
              const { stroke, fill, dashes, marker } = looks[i]
              const hoveredPoint = hovered !== undefined && pointOn(period, hovered)
              return (
                <g key={period.period}>
                  {stretches(period.points).map((stretch) =>
                    stretch.length === 1 ? (
                      <path key={stretch[0].day} className={fill} d={marker} transform={at(stretch[0])} />
                    ) : (
                      <polyline
                        key={stretch[0].day}
                        className={`fill-none ${stroke}`}
                        strokeWidth={1.75}
                        strokeLinejoin="round"
                        strokeLinecap="round"
                        strokeDasharray={dashes}
                        points={stretch.map((p) => `${x(p.day)},${y(p.average)}`).join(' ')}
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
            <p className="mb-1 text-muted">Day {hovered}</p>
            <ul className="grid gap-0.5 tabular-nums">
              {periods.map((period, i) => (
                <li key={period.period} className="flex items-center gap-2">
                  <Swatch index={i} />
                  <span>{monthName(period.period)}</span>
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
          <table aria-label="Average of each day" className="w-full tabular-nums">
            <thead className="text-left text-muted">
              <tr>
                <th className="py-1 pr-4 font-normal">Day</th>
                {periods.map((period, i) => (
                  <th key={period.period} className="py-1 pr-4 font-normal">
                    <Swatch index={i} /> {monthName(period.period)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {Array.from({ length: days }, (_, i) => i + 1).map((day) => (
                <tr key={day} className="border-t border-line">
                  <th scope="row" className="py-1 pr-4 text-left font-normal">
                    {day}
                  </th>
                  {periods.map((period) => (
                    <td key={period.period} className="py-1 pr-4">
                      {describe(period, day)}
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

// The days in a row with Readings, so a day without any leaves a gap rather than a line drawn across it.
function stretches(points: DayPoint[]) {
  const found: DayPoint[][] = []
  for (const point of points) {
    const last = found.at(-1)
    if (last?.at(-1)!.day === point.day - 1) last!.push(point)
    else found.push([point])
  }
  return found
}
