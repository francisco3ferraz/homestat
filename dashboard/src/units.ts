import type { MetricKind } from './api/client'

/** How a Metric's values are measured, as people read it: its unit, or yes/no for a boolean Metric. */
export function describeUnit(unit: string | null, kind: MetricKind) {
  return kind === 'boolean' ? 'yes/no' : (unit ?? '')
}
