import type { PeriodFigures } from '../../api/client'
import { formatValue } from '../../lib/units'
import type { Measure } from './measure'
import { kinds, periodName, type PeriodKind } from './periods'
import Swatch from './Swatch'

/** One Room's figures for each Period, latest first, each against the latest. */
export default function FiguresTable({ periods, kind, measure }: { periods: PeriodFigures[]; kind: PeriodKind; measure: Measure }) {
  const { yesNo, unit } = measure
  const show = (value: number | null) => (value === null ? '—' : formatValue(value, unit))
  return (
    <div className="overflow-x-auto">
      <table aria-label="Figures" className="w-full text-sm tabular-nums">
        <thead className="text-left text-xs whitespace-nowrap text-muted">
          <tr>
            <th className="px-5 py-2 font-normal first-letter:uppercase">{kinds[kind].one}</th>
            <th className="px-5 py-2 font-normal">{measure.average}</th>
            {!yesNo && (
              <>
                <th className="px-5 py-2 font-normal">Minimum</th>
                <th className="px-5 py-2 font-normal">Maximum</th>
              </>
            )}
            <th className="px-5 py-2 font-normal">
              {measure.against} {periodName(periods[0].period)}
            </th>
            <th className="px-5 py-2 font-normal">With Readings</th>
          </tr>
        </thead>
        <tbody>
          {periods.map((p, i) => (
            <tr key={p.period} className="border-t border-line whitespace-nowrap">
              <th scope="row" className="px-5 py-2.5 text-left font-medium">
                <span className="mr-3">
                  <Swatch index={i} />
                </span>
                {periodName(p.period)}
              </th>
              <td className="px-5 py-2.5">{show(p.average)}</td>
              {!yesNo && (
                <>
                  <td className="px-5 py-2.5">{show(p.min)}</td>
                  <td className="px-5 py-2.5">{show(p.max)}</td>
                </>
              )}
              <td className="px-5 py-2.5">{i === 0 || p.difference === null ? '—' : describeDifference(p.difference, unit)}</td>
              <td className="px-5 py-2.5 text-muted">
                {p.daysWithReadings} of {p.days} {p.days === 1 ? 'day' : 'days'}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function describeDifference(difference: number, unit: string | null) {
  // 60% against 50% is 10 points higher: "10% higher" would also mean 55%.
  const differenceUnit = unit === '%' ? 'points' : unit
  const size = formatValue(Math.abs(difference), differenceUnit)
  if (size === formatValue(0, differenceUnit)) return 'the same'
  return `${size} ${difference > 0 ? 'higher' : 'lower'}`
}
