import type { MetricKind } from '../api/client'

/** A value with its unit, as people read it, such as "21.4 °C", "48%" or "Yes". */
export function formatValue(value: boolean | number, unit: string | null) {
  if (typeof value === 'boolean') return value ? 'Yes' : 'No'
  const number = value.toLocaleString(undefined, { maximumFractionDigits: 1 })
  if (!unit) return number
  return unit === '%' ? `${number}%` : `${number} ${unit}`
}

/** How a Metric's values are measured, as people read it: its unit, or yes/no for a boolean Metric. */
export function describeUnit(unit: string | null, kind: MetricKind) {
  return kind === 'boolean' ? 'yes/no' : (unit ?? '')
}
