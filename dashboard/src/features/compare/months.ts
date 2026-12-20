import type { PeriodOption } from '../../api/client'

/** How many months a Comparison takes. */
export const fewestMonths = 2
export const mostMonths = 5

/** A month such as "2026-12" as people read it: "December 2026", or only "Dec" where its year is already said. */
export function monthName(month: string, style: 'full' | 'short' = 'full') {
  const options: Intl.DateTimeFormatOptions = style === 'full' ? { month: 'long', year: 'numeric' } : { month: 'short' }
  return new Date(`${month}-01T00:00Z`).toLocaleDateString(undefined, { ...options, timeZone: 'UTC' })
}

/**
 * What the page opens on: the latest month against the same one a year earlier, or the latest before it if that one
 * has no Readings. A month with Readings only today has no figures, so it is passed over.
 * @param offered Latest first.
 * @returns Nothing when there aren't two to compare.
 */
export function openingMonths(offered: PeriodOption[]) {
  const months = offered.filter((m) => m.hasCompletedDay).map((m) => m.period)
  if (months.length < fewestMonths) return undefined
  const [latest, before] = months
  const yearEarlier = `${Number(latest.slice(0, 4)) - 1}${latest.slice(4)}`
  return [latest, months.includes(yearEarlier) ? yearEarlier : before]
}
