import type { Alert, AlertRule, Notification } from '../../api/client'
import Panel from '../../components/Panel'
import { formatDuration, formatTime } from '../../lib/time'
import { describeResolveReason } from './rules'

type Step = { title: string; when: string; note?: string; reached: boolean; tone: string }

/** An Alert's life: when its condition started holding, when it fired and when it resolved, and why. */
export default function AlertTimeline({ alert, rule, notifications }: { alert: Alert; rule?: AlertRule; notifications?: Notification[] }) {
  const toldWhenFired = notifications?.filter((n) => n.subject === 'alert-fired').length

  const steps: Step[] = [
    { title: 'Condition started holding', when: formatTime(alert.startedAt), reached: true, tone: 'bg-pend' },
    alert.firedAt
      ? {
          title: 'Fired',
          when: formatTime(alert.firedAt),
          note: toldWhenFired === undefined ? undefined : `${toldWhenFired} ${toldWhenFired === 1 ? 'Notification' : 'Notifications'}`,
          reached: true,
          tone: 'bg-fire',
        }
      : {
          title: 'Fires if it keeps holding',
          // Editing, disabling or deleting a rule cancels its Pending Alerts, so a Pending Alert's rule is the one it started under.
          when: rule
            ? `after ${formatDuration(rule.sustainSeconds)}, at ${formatTime(Date.parse(alert.startedAt) + rule.sustainSeconds * 1000)}`
            : 'once it has held for the rule’s sustain duration',
          note: 'nobody told yet',
          reached: false,
          tone: 'bg-fire',
        },
    alert.resolvedAt
      ? { title: 'Resolved', when: formatTime(alert.resolvedAt), note: describeResolveReason(alert), reached: true, tone: 'bg-ok' }
      : { title: 'Resolved', when: 'not yet: the condition still holds', reached: false, tone: 'bg-ok' },
  ]

  return (
    <Panel title="Timeline">
      <ol className="px-5 py-4">
        {steps.map((step) => (
          <li key={step.title} className="relative pb-5 pl-7 last:pb-0">
            <span
              aria-hidden
              className={`absolute top-1 left-0 size-3.5 rounded-full border-2 ${step.reached ? `border-transparent ${step.tone}` : 'border-line bg-card'}`}
            />
            <div className={`text-sm font-medium ${step.reached ? '' : 'text-muted'}`}>{step.title}</div>
            <div className="text-sm text-muted">
              {step.when}
              {step.note && ` · ${step.note}`}
            </div>
          </li>
        ))}
      </ol>
    </Panel>
  )
}
