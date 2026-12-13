import type { Alert, AlertRule, ConditionOperator, Device, Metric, Room, RuleCondition } from '../../api/client'
import { deviceName } from '../devices/device'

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

/** What a rule covers as the Admin set it up, such as "Room Rule · all Rooms" or "Device Rule · Kitchen". */
export function describeCoverage(rule: AlertRule, devices: Device[] | undefined, rooms: Room[] | undefined) {
  if (rule.deviceId !== null) {
    const device = devices?.find((d) => d.id === rule.deviceId)
    return `Device Rule · ${device ? deviceName(device) : rule.deviceId}`
  }
  if (rule.allRooms) return 'Room Rule · all Rooms'
  const names = rule.roomIds.map((id) => rooms?.find((r) => r.id === id)?.name).filter((name) => name !== undefined)
  return names.length > 0 ? `Room Rule · ${names.join(', ')}` : 'Room Rule · no Rooms (theirs were deleted)'
}

/**
 * Every rule covering a Device, enabled or not, as the backend applies them: its own Device Rules, and the Room Rules
 * covering its Room on each Metric where no enabled Device Rule replaces them. A disabled Device Rule replaces
 * nothing. An Unassigned Device is in no Room, so no Room Rule covers it, not even one covering every Room.
 */
export function rulesCovering(rules: AlertRule[] | undefined, device: Device) {
  const deviceRules = (rules ?? []).filter((r) => r.deviceId === device.id)
  const replaced = new Set(deviceRules.filter((r) => r.enabled).map((r) => r.metric))
  const roomId = device.roomId
  const roomRules = roomId === null ? [] : (rules ?? []).filter((r) => !replaced.has(r.metric) && roomRuleCovers(r, roomId))
  return [...deviceRules, ...roomRules]
}

/** Whether the rule is a Room Rule covering the Room, enabled or not. */
export function roomRuleCovers(rule: AlertRule, roomId: string) {
  return rule.deviceId === null && (rule.allRooms || rule.roomIds.includes(roomId))
}

/** The enabled rules on a Device's Metric: its Device Rules if it has any, or else the Room Rules covering its Room. */
export function applicableRules(rules: AlertRule[] | undefined, device: Device, metric: string) {
  return rulesCovering(rules, device).filter((r) => r.enabled && r.metric === metric)
}

const resolveReasons: Record<NonNullable<Alert['resolveReason']>, string> = {
  cleared: 'condition cleared',
  'device-moved': 'Device moved',
  'device-forgotten': 'Device forgotten',
  'rule-edited': 'rule edited',
  'rule-deleted': 'rule deleted',
  'rule-disabled': 'rule disabled',
  'no-longer-applies': 'rule no longer applies',
}

/** Why a Resolved Alert ended, such as "Device moved", or nothing for an Alert still open. */
export function describeResolveReason(alert: Alert) {
  return alert.resolveReason ? resolveReasons[alert.resolveReason] : ''
}

/** The Reading behind an Alert, with its Metric's unit. */
export function formatAlertValue(alert: Alert, metrics: Metric[] | undefined) {
  if (typeof alert.value === 'boolean') return alert.value ? 'Yes' : 'No'
  const unit = metrics?.find((m) => m.key === alert.metric)?.unit
  return `${alert.value.toLocaleString(undefined, { maximumFractionDigits: 2 })}${unit ? ` ${unit}` : ''}`
}
