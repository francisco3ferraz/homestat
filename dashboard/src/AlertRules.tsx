import { useId, useState, type FormEvent } from 'react'
import type { AlertRule, AlertRuleRequest, ConditionOperator, Device, Metric, Room } from './api/client'
import { booleanOperators, describeRule, numericOperators } from './rules'
import type { Home } from './useHome'

type Props = {
  rules: AlertRule[]
  devices: Device[]
  rooms: Room[]
  metrics: Metric[]
  home: Home
}

export default function AlertRules({ rules, devices, rooms, metrics, home }: Props) {
  const [adding, setAdding] = useState(false)

  return (
    <section aria-labelledby="alert-rules-heading">
      <h1 id="alert-rules-heading">Alert Rules</h1>
      <p className="hint">
        A Room Rule covers every Device in its Rooms. A Device Rule covers one Device, and replaces the Room Rules on the
        same Metric for it.
      </p>
      {metrics.length === 0 ? (
        <p>No Metrics yet. Rules can be added once Devices announce some.</p>
      ) : adding ? (
        <RuleForm
          devices={devices}
          rooms={rooms}
          metrics={metrics}
          submitLabel="Add Alert Rule"
          onCancel={() => setAdding(false)}
          onSubmit={async (rule) => (await home.createRule(rule)) && setAdding(false)}
        />
      ) : (
        <button type="button" onClick={() => setAdding(true)}>
          New Alert Rule
        </button>
      )}
      {rules.length === 0 ? (
        <p className="hint">No Alert Rules yet.</p>
      ) : (
        <ul className="rule-list">
          {rules.map((rule) => (
            <RuleItem key={rule.id} rule={rule} devices={devices} rooms={rooms} metrics={metrics} home={home} />
          ))}
        </ul>
      )}
    </section>
  )
}

function RuleItem({ rule, devices, rooms, metrics, home }: { rule: AlertRule } & Omit<Props, 'rules'>) {
  const [editing, setEditing] = useState(false)
  const description = describeRule(rule, metrics)

  if (editing) {
    return (
      <li className="rule">
        <RuleForm
          rule={rule}
          devices={devices}
          rooms={rooms}
          metrics={metrics}
          submitLabel="Save"
          onCancel={() => setEditing(false)}
          onSubmit={async (edited) => (await home.editRule(rule.id, edited)) && setEditing(false)}
        />
      </li>
    )
  }

  return (
    <li className={rule.enabled ? 'rule' : 'rule disabled'} aria-label={description}>
      <span className="rule-name">{description}</span>
      <span className="meta">
        {describeScope(rule, devices, rooms)}
        {rule.sustainSeconds > 0 && ` · sustained ${rule.sustainSeconds} s`}
        {rule.reminderSeconds !== null && ` · reminds every ${rule.reminderSeconds / 60} min`}
        {!rule.enabled && ' · disabled'}
      </span>
      <button type="button" onClick={() => setEditing(true)}>
        Edit
      </button>
      <button type="button" onClick={() => home.setRuleEnabled(rule.id, !rule.enabled)}>
        {rule.enabled ? 'Disable' : 'Enable'}
      </button>
      <button type="button" onClick={() => confirm(`Delete the rule ${description}?`) && home.deleteRule(rule.id)}>
        Delete
      </button>
    </li>
  )
}

function describeScope(rule: AlertRule, devices: Device[], rooms: Room[]) {
  if (rule.deviceId !== null) {
    const device = devices.find((d) => d.id === rule.deviceId)
    return `on ${device?.name ?? rule.deviceId}`
  }
  if (rule.allRooms) return 'in every Room'
  if (rule.roomIds.length === 0) return 'in no Rooms (theirs were deleted)'
  return `in ${rule.roomIds.map((id) => rooms.find((r) => r.id === id)?.name ?? 'a deleted Room').join(', ')}`
}

type Scope = 'all-rooms' | 'rooms' | 'device'

type FormProps = {
  rule?: AlertRule
  devices: Device[]
  rooms: Room[]
  metrics: Metric[]
  submitLabel: string
  onSubmit: (rule: AlertRuleRequest) => void
  onCancel: () => void
}

function RuleForm({ rule, devices, rooms, metrics, submitLabel, onSubmit, onCancel }: FormProps) {
  const id = useId()
  const [metricKey, setMetricKey] = useState(rule?.metric ?? metrics[0].key)
  const [scope, setScope] = useState<Scope>(rule?.deviceId ? 'device' : rule && !rule.allRooms ? 'rooms' : 'all-rooms')
  const [roomIds, setRoomIds] = useState(rule?.roomIds ?? [])
  const [deviceId, setDeviceId] = useState(rule?.deviceId ?? devices[0]?.id ?? '')
  const metric = metrics.find((m) => m.key === metricKey)
  const operators = metric?.kind === 'boolean' ? booleanOperators : numericOperators
  const [chosenOperator, setOperator] = useState<ConditionOperator>(rule?.condition.operator ?? operators[0].value)
  const operator = operators.some((o) => o.value === chosenOperator) ? chosenOperator : operators[0].value

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const number = (name: string) => (form.get(name) === null || form.get(name) === '' ? null : Number(form.get(name)))
    const reminderMinutes = number('reminder')
    onSubmit({
      metric: metricKey,
      deviceId: scope === 'device' ? deviceId : null,
      allRooms: scope === 'all-rooms',
      roomIds: scope === 'rooms' ? roomIds : null,
      condition: { operator, threshold: number('threshold'), min: number('min'), max: number('max') },
      sustainSeconds: number('sustain') ?? 0,
      reminderSeconds: reminderMinutes === null ? null : Math.round(reminderMinutes * 60),
    })
  }

  return (
    <form className="rule-form" onSubmit={submit} aria-label={rule ? 'Edit Alert Rule' : 'New Alert Rule'}>
      <label>
        Metric{' '}
        <select value={metricKey} onChange={(e) => setMetricKey(e.target.value)}>
          {metrics.map((m) => (
            <option key={m.key} value={m.key}>
              {m.name}
            </option>
          ))}
        </select>
      </label>
      <label>
        Condition{' '}
        <select value={operator} onChange={(e) => setOperator(e.target.value as ConditionOperator)}>
          {operators.map((o) => (
            <option key={o.value} value={o.value}>
              {o.label}
            </option>
          ))}
        </select>
      </label>
      {operator === 'outside' ? (
        <>
          <input
            name="min"
            type="number"
            step="any"
            aria-label="Lowest value"
            placeholder="min"
            defaultValue={rule?.condition.min ?? ''}
            required
          />
          <input
            name="max"
            type="number"
            step="any"
            aria-label="Highest value"
            placeholder="max"
            defaultValue={rule?.condition.max ?? ''}
            required
          />
        </>
      ) : (
        metric?.kind !== 'boolean' && (
          <input
            name="threshold"
            type="number"
            step="any"
            aria-label="Threshold"
            defaultValue={rule?.condition.threshold ?? ''}
            required
          />
        )
      )}
      {metric?.kind === 'numeric' && metric.unit && <span>{metric.unit}</span>}
      <fieldset>
        <legend>Applies to</legend>
        <label>
          <input type="radio" name={`${id}-scope`} checked={scope === 'all-rooms'} onChange={() => setScope('all-rooms')} /> Every Room
        </label>
        <label>
          <input type="radio" name={`${id}-scope`} checked={scope === 'rooms'} onChange={() => setScope('rooms')} /> Chosen Rooms
        </label>
        <label>
          <input type="radio" name={`${id}-scope`} checked={scope === 'device'} onChange={() => setScope('device')} /> One Device
        </label>
        {scope === 'rooms' &&
          (rooms.length === 0 ? (
            <p className="hint">No Rooms yet.</p>
          ) : (
            rooms.map((room) => (
              <label key={room.id}>
                <input
                  type="checkbox"
                  checked={roomIds.includes(room.id)}
                  onChange={(e) => setRoomIds(e.target.checked ? [...roomIds, room.id] : roomIds.filter((r) => r !== room.id))}
                />{' '}
                {room.name}
              </label>
            ))
          ))}
        {scope === 'device' && (
          <select aria-label="Device" value={deviceId} onChange={(e) => setDeviceId(e.target.value)} required>
            {devices.map((d) => (
              <option key={d.id} value={d.id}>
                {d.name ?? d.id}
              </option>
            ))}
          </select>
        )}
      </fieldset>
      <label>
        Sustained for (s){' '}
        <input name="sustain" type="number" min={0} step={1} defaultValue={rule?.sustainSeconds ?? 0} />
      </label>
      <label>
        Remind every (min){' '}
        <input
          name="reminder"
          type="number"
          min={1}
          step="any"
          placeholder="never"
          defaultValue={rule?.reminderSeconds ? rule.reminderSeconds / 60 : ''}
        />
      </label>
      <div className="inline-form">
        <button type="submit">{submitLabel}</button>
        <button type="button" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  )
}
