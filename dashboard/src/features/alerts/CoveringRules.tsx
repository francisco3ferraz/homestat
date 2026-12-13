import { Link } from 'react-router'
import type { AlertRule, Device, Room } from '../../api/client'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import { describeRule, roomRuleCovers, rulesCovering } from './rules'

// What each rule covers, as the Admin set it up: the Device itself, or the Rooms of a Room Rule. An enabled Device Rule
// says when it replaces Room Rules covering the Device's Room, since those are then left out of the list.
function describeCoverage(rule: AlertRule, device: Device, rules: AlertRule[] | undefined, rooms: Room[] | undefined) {
  if (rule.deviceId !== null) {
    const roomId = device.roomId
    const replaces = rule.enabled && roomId !== null && (rules ?? []).some((r) => r.metric === rule.metric && roomRuleCovers(r, roomId))
    return replaces ? 'Device Rule, replaces the Room Rules on its Metric' : 'Device Rule'
  }
  if (rule.allRooms) return 'Room Rule, all Rooms'
  const names = rule.roomIds.map((id) => rooms?.find((r) => r.id === id)?.name).filter((name) => name !== undefined)
  return names.length > 0 ? `Room Rule, in ${names.join(', ')}` : 'Room Rule, chosen Rooms'
}

/** The Alert Rules covering this Device. A Device Rule replaces the Room Rules on its Metric, so those are left out. */
export default function CoveringRules({ device }: { device: Device }) {
  const { rules, rooms, metrics } = useHomeData()
  const covering = rulesCovering(rules, device)

  return (
    <Panel
      title="Alert Rules covering this Device"
      action={
        <Link to="/alerts?tab=rules" className="text-sm text-muted hover:text-ink">
          Manage
        </Link>
      }
    >
      {covering.length === 0 ? (
        <p className="px-5 py-4 text-sm text-muted">
          {device.roomId === null
            ? 'None. No Room Rule covers an Unassigned Device; place it in a Room, or add a Device Rule.'
            : 'None. No Alert Rule covers this Device.'}
        </p>
      ) : (
        <ul className="divide-y divide-line text-sm">
          {covering.map((rule) => {
            const name = describeRule(rule, metrics)
            return (
              <li key={rule.id} aria-label={name} className="flex flex-wrap justify-between gap-x-4 gap-y-1 px-5 py-2.5">
                <span className={rule.enabled ? 'font-medium' : 'text-muted line-through'}>{name}</span>
                <span className="text-muted">
                  {describeCoverage(rule, device, rules, rooms)}
                  {!rule.enabled && ' · disabled'}
                </span>
              </li>
            )
          })}
        </ul>
      )}
    </Panel>
  )
}
