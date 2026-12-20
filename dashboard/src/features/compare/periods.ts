import type { PeriodOption } from '../../api/client'

/** How many Periods a Comparison takes. */
export const fewestPeriods = 2
export const mostPeriods = 5

export type PeriodKind = 'months' | 'seasons' | 'years'

/** What each kind of Period is called, by the name the URL and the API's options give it. */
export const kinds: Record<PeriodKind, { one: string; many: string; heading: string }> = {
  months: { one: 'month', many: 'months', heading: 'Months' },
  seasons: { one: 'Season', many: 'Seasons', heading: 'Seasons' },
  years: { one: 'year', many: 'years', heading: 'Years' },
}

/** A Period as people read it: "December 2026", "Winter 2026/27" or "2026". */
export function periodName(period: string) {
  const [year, part] = period.split('-')
  if (part === undefined) return year
  if (/^\d/.test(part))
    return new Date(`${period}-01T00:00Z`).toLocaleDateString(undefined, { month: 'long', year: 'numeric', timeZone: 'UTC' })
  const season = part[0].toUpperCase() + part.slice(1)
  return part === 'winter' ? `${season} ${year}/${String(Number(year) + 1).slice(-2)}` : `${season} ${year}`
}

/** @param month Its number, January being 1. */
export function monthName(month: number, style: 'long' | 'short' = 'long') {
  return new Date(Date.UTC(2000, month - 1)).toLocaleDateString(undefined, { month: style, timeZone: 'UTC' })
}

/**
 * What the page opens on: the latest Period against the same one a year earlier, or the latest before it if that one
 * has no Readings. A Period with Readings only today has no figures, so it is passed over.
 * @param offered All of one kind, latest first.
 * @returns Nothing when there aren't two to compare.
 */
export function openingPeriods(offered: PeriodOption[]) {
  const periods = offered.filter((p) => p.hasReadingsBeforeToday).map((p) => p.period)
  if (periods.length < fewestPeriods) return undefined
  const [latest, before] = periods
  const yearEarlier = `${Number(latest.slice(0, 4)) - 1}${latest.slice(4)}`
  return [latest, periods.includes(yearEarlier) ? yearEarlier : before]
}
