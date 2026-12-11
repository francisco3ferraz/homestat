import type { Alert, AlertRule, ConditionOperator, Device, Metric, RuleCondition } from './api/client'

export const numericOperators: { value: ConditionOperator; label: string }[] = [
  { value: 'greater-than', label: 'above' },
  { value: 'at-least', label: 'at least' },
  { value: 'less-than', label: 'below' },
  { value: 'at-most', label: 'at most' },
  { value: 'outside', label: 'outside' },
]

export const booleanOperators: { value: ConditionOperator; label: string }[] = [
  { value: 'is-yes', label: 'is yes' },
  { value: 'is-no', label: 'is no' },
]

/** A condition as people read it, such as "above 30 °C", "outside 18–25 %" or "is yes". */
export function describeCondition(condition: RuleCondition, metric: Metric | undefined) {
  const unit = metric?.kind === 'numeric' && metric.unit ? ` ${metric.unit}` : ''
  const number = (value: number | null | undefined) => (value ?? 0).toLocaleString(undefined, { maximumFractionDigits: 2 })
  if (condition.operator === 'outside') return `outside ${number(condition.min)}–${number(condition.max)}${unit}`
  const label = [...numericOperators, ...booleanOperators].find((o) => o.value === condition.operator)!.label
  return booleanOperators.some((o) => o.value === condition.operator) ? label : `${label} ${number(condition.threshold)}${unit}`
}

/** A rule's Metric and condition, such as "Temperature above 30 °C". */
export function describeRule(rule: { metric: string; condition: RuleCondition }, metrics: Metric[] | undefined) {
  const metric = metrics?.find((m) => m.key === rule.metric)
  return `${metric?.name ?? rule.metric} ${describeCondition(rule.condition, metric)}`
}

/**
 * The enabled rules on a Device's Metric, as the backend applies them: the Device's own Device Rules if it has any,
 * or else the Room Rules covering its Room. An Unassigned Device is in no Room, so no Room Rule covers it.
 */
export function applicableRules(rules: AlertRule[] | undefined, device: Device, metric: string) {
  const enabled = (rules ?? []).filter((r) => r.enabled && r.metric === metric)
  const deviceRules = enabled.filter((r) => r.deviceId === device.id)
  if (deviceRules.length > 0) return deviceRules
  const roomId = device.roomId
  if (roomId === null) return []
  return enabled.filter((r) => r.deviceId === null && (r.allRooms || r.roomIds.includes(roomId)))
}

/** The Reading behind an Alert, with its Metric's unit. */
export function formatAlertValue(alert: Alert, metrics: Metric[] | undefined) {
  if (typeof alert.value === 'boolean') return alert.value ? 'Yes' : 'No'
  const unit = metrics?.find((m) => m.key === alert.metric)?.unit
  return `${alert.value.toLocaleString(undefined, { maximumFractionDigits: 2 })}${unit ? ` ${unit}` : ''}`
}
