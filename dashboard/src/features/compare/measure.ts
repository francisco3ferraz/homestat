import type { Comparison, Metric } from '../../api/client'
import { paddedDomain } from '../../components/chart'

/** How a Metric's averages read: a yes/no Metric's are the percentage of yes, which has no minimum or maximum. */
export type Measure = { yesNo: boolean; unit: string | null; average: string; averageOf: string; against: string }

export function measureOf({ kind, unit }: Metric): Measure {
  return kind === 'boolean'
    ? { yesNo: true, unit: '%', average: 'Percentage of yes', averageOf: 'Percentage of yes in', against: 'Against' }
    : { yesNo: false, unit, average: 'Average', averageOf: 'Average of', against: 'Average against' }
}

/** A yes/no Metric's Comparison with its shares of yes, from 0 to 1, as percentages. */
export function inPercent(comparison: Comparison): Comparison {
  const percent = (share: number | null) => (share === null ? null : share * 100)
  return {
    ...comparison,
    rooms: comparison.rooms.map(({ room, periods }) => ({
      room,
      periods: periods.map((p) => ({
        ...p,
        average: percent(p.average),
        difference: percent(p.difference),
        points: p.points.map((point) => ({ ...point, average: point.average * 100 })),
      })),
    })),
  }
}

/** The span of the vertical axis all Rooms share. A percentage of yes never leaves 0 to 100, so neither does its axis. */
export function sharedDomain({ rooms }: Comparison, { yesNo }: Measure): [number, number] {
  const [lo, hi] = paddedDomain(rooms.flatMap((r) => r.periods.flatMap((p) => p.points.map((point) => point.average))))
  return yesNo ? [Math.max(lo, 0), Math.min(hi, 100)] : [lo, hi]
}
