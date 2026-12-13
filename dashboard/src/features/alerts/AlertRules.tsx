import type { AlertRule } from '../../api/client'
import { button, dangerButton } from '../../components/buttons'
import Switch from '../../components/Switch'
import { useHomeData } from '../../home/context'
import { formatDuration } from '../../lib/time'
import AlertStatus from './AlertStatus'
import { describeCoverage, describeRule } from './rules'

/** Every Alert Rule, each switched on or off in place, edited in the rule dialog or deleted. */
export default function AlertRules({ onEdit }: { onEdit: (rule: AlertRule) => void }) {
  const { rules = [], alerts, devices, rooms, metrics, setRuleEnabled, deleteRule } = useHomeData()

  return (
    <section aria-label="Alert Rules" className="overflow-hidden rounded-2xl border border-line">
      {rules.length === 0 ? (
        <p className="px-5 py-4 text-sm text-muted">
          {metrics?.length === 0 ? 'No Alert Rules yet. Rules can be added once Devices announce some Metrics.' : 'No Alert Rules yet.'}
        </p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-xs text-muted">
              <tr>
                <th className="px-5 py-2 font-normal">On</th>
                <th className="px-5 py-2 font-normal">Condition</th>
                <th className="px-5 py-2 font-normal">Covers</th>
                <th className="px-5 py-2 font-normal">Sustained</th>
                <th className="px-5 py-2 font-normal">Reminder</th>
                <th className="px-5 py-2 font-normal">Alerts</th>
                <th className="px-5 py-2 font-normal">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {rules.map((rule) => {
                const description = describeRule(rule, metrics)
                const firing = alerts?.some((a) => a.ruleId === rule.id && a.status === 'firing') ?? false
                return (
                  <tr key={rule.id} className={`border-t border-line ${rule.enabled ? '' : 'text-muted'}`}>
                    <td className="px-5 py-2.5">
                      <Switch
                        checked={rule.enabled}
                        label={`${description} enabled`}
                        onChange={(enabled) => setRuleEnabled(rule.id, enabled)}
                      />
                    </td>
                    <td className="px-5 py-2.5">
                      <span className={rule.enabled ? 'font-medium' : ''}>{description}</span>
                      {!rule.enabled && <div className="text-xs">disabled</div>}
                    </td>
                    <td className="px-5 py-2.5">{describeCoverage(rule, devices, rooms)}</td>
                    <td className="px-5 py-2.5 whitespace-nowrap">
                      {rule.sustainSeconds > 0 ? formatDuration(rule.sustainSeconds) : 'at once'}
                    </td>
                    <td className="px-5 py-2.5 whitespace-nowrap">
                      {rule.reminderSeconds === null ? 'never' : `every ${formatDuration(rule.reminderSeconds)}`}
                    </td>
                    <td className="px-5 py-2.5">{firing && <AlertStatus status="firing" />}</td>
                    <td className="px-5 py-2.5">
                      <div className="flex justify-end gap-2">
                        <button type="button" onClick={() => onEdit(rule)} className={button}>
                          Edit
                        </button>
                        <button
                          type="button"
                          onClick={() => confirm(`Delete the rule ${description}?`) && deleteRule(rule.id)}
                          className={dangerButton}
                        >
                          Delete
                        </button>
                      </div>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
