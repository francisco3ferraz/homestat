import { useId, useState, type FormEvent } from 'react'
import type { AlertRule, AlertRuleRequest, ConditionOperator } from '../../api/client'
import { button, primaryButton } from '../../components/buttons'
import Dialog from '../../components/Dialog'
import { field } from '../../components/fields'
import { useHomeData } from '../../home/context'
import { deviceName } from '../devices/device'
import { booleanOperators, numericOperators } from './rules'

type Coverage = 'all-rooms' | 'rooms' | 'device'

/**
 * A new Alert Rule, or the given one to edit, in a dialog over the list. It stays open, saying why, when the backend
 * refuses the rule.
 */
export default function RuleDialog({ rule, onClose }: { rule?: AlertRule; onClose: () => void }) {
  const { devices = [], rooms = [], metrics = [], error, createRule, editRule } = useHomeData()
  const id = useId()
  const [metricKey, setMetricKey] = useState(rule?.metric ?? metrics[0]?.key ?? '')
  const [coverage, setCoverage] = useState<Coverage>(rule?.deviceId ? 'device' : rule && !rule.allRooms ? 'rooms' : 'all-rooms')
  const [roomIds, setRoomIds] = useState(rule?.roomIds ?? [])
  const [deviceId, setDeviceId] = useState(rule?.deviceId ?? devices[0]?.id ?? '')
  const [saving, setSaving] = useState(false)
  const [refused, setRefused] = useState(false)
  const metric = metrics.find((m) => m.key === metricKey)
  const operators = metric?.kind === 'boolean' ? booleanOperators : numericOperators
  const [chosenOperator, setOperator] = useState<ConditionOperator>(rule?.condition.operator ?? operators[0].value)
  const operator = operators.some((o) => o.value === chosenOperator) ? chosenOperator : operators[0].value
  const unit = metric?.kind === 'numeric' && metric.unit ? <span className="text-sm text-muted">{metric.unit}</span> : null

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const numberField = (name: string) => (form.get(name) === null || form.get(name) === '' ? null : Number(form.get(name)))
    const reminderMinutes = numberField('reminder')
    const request: AlertRuleRequest = {
      metric: metricKey,
      deviceId: coverage === 'device' ? deviceId : null,
      allRooms: coverage === 'all-rooms',
      roomIds: coverage === 'rooms' ? roomIds : null,
      condition: { operator, threshold: numberField('threshold'), min: numberField('min'), max: numberField('max') },
      sustainSeconds: numberField('sustain') ?? 0,
      reminderSeconds: reminderMinutes === null ? null : Math.round(reminderMinutes * 60),
    }
    setSaving(true)
    const saved = rule ? await editRule(rule.id, request) : await createRule(request)
    setSaving(false)
    setRefused(!saved)
    if (saved) onClose()
  }

  return (
    <Dialog title={rule ? 'Edit rule' : 'New rule'} onClose={onClose}>
      <form onSubmit={submit} className="grid gap-4 text-sm">
        <div className="grid gap-4 sm:grid-cols-2">
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-metric`}>Metric</label>
            <select id={`${id}-metric`} value={metricKey} onChange={(e) => setMetricKey(e.target.value)} className={field}>
              {metrics.map((m) => (
                <option key={m.key} value={m.key}>
                  {m.name}
                </option>
              ))}
            </select>
          </div>
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-condition`}>Condition</label>
            <div className="flex items-center gap-2">
              <select
                id={`${id}-condition`}
                value={operator}
                onChange={(e) => setOperator(e.target.value as ConditionOperator)}
                className={field}
              >
                {operators.map((o) => (
                  <option key={o.value} value={o.value}>
                    {o.label}
                  </option>
                ))}
              </select>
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
                    className={`${field} w-20`}
                  />
                  <span className="text-muted">–</span>
                  <input
                    name="max"
                    type="number"
                    step="any"
                    aria-label="Highest value"
                    placeholder="max"
                    defaultValue={rule?.condition.max ?? ''}
                    required
                    className={`${field} w-20`}
                  />
                  {unit}
                </>
              ) : (
                metric?.kind !== 'boolean' && (
                  <>
                    <input
                      name="threshold"
                      type="number"
                      step="any"
                      aria-label="Threshold"
                      defaultValue={rule?.condition.threshold ?? ''}
                      required
                      className={`${field} w-24`}
                    />
                    {unit}
                  </>
                )
              )}
            </div>
          </div>
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-sustain`}>Sustained for</label>
            <div className="flex items-center gap-2">
              <input
                id={`${id}-sustain`}
                name="sustain"
                type="number"
                min={0}
                step={1}
                defaultValue={rule?.sustainSeconds ?? 0}
                className={`${field} w-24`}
              />
              <span className="text-muted">s, 0 fires at once</span>
            </div>
          </div>
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-reminder`}>Remind every</label>
            <div className="flex items-center gap-2">
              <input
                id={`${id}-reminder`}
                name="reminder"
                type="number"
                min={1}
                step="any"
                placeholder="never"
                defaultValue={rule?.reminderSeconds ? rule.reminderSeconds / 60 : ''}
                className={`${field} w-24`}
              />
              <span className="text-muted">min while Firing</span>
            </div>
          </div>
        </div>

        <fieldset className="grid gap-2">
          <legend className="mb-1.5">Covers</legend>
          <div className="flex flex-wrap gap-x-5 gap-y-1">
            <label className="flex items-center gap-1.5">
              <input type="radio" name={`${id}-coverage`} checked={coverage === 'all-rooms'} onChange={() => setCoverage('all-rooms')} />
              Every Room
            </label>
            <label className="flex items-center gap-1.5">
              <input type="radio" name={`${id}-coverage`} checked={coverage === 'rooms'} onChange={() => setCoverage('rooms')} />
              Chosen Rooms
            </label>
            <label className="flex items-center gap-1.5">
              <input type="radio" name={`${id}-coverage`} checked={coverage === 'device'} onChange={() => setCoverage('device')} />
              One Device
            </label>
          </div>
          {coverage === 'rooms' &&
            (rooms.length === 0 ? (
              <p className="text-muted">No Rooms yet.</p>
            ) : (
              <div className="flex flex-wrap gap-x-5 gap-y-1 rounded-lg bg-sunk px-3 py-2">
                {rooms.map((room) => (
                  <label key={room.id} className="flex items-center gap-1.5">
                    <input
                      type="checkbox"
                      checked={roomIds.includes(room.id)}
                      onChange={(e) => setRoomIds(e.target.checked ? [...roomIds, room.id] : roomIds.filter((r) => r !== room.id))}
                    />
                    {room.name}
                  </label>
                ))}
              </div>
            ))}
          {coverage === 'device' && (
            <select aria-label="Device" value={deviceId} onChange={(e) => setDeviceId(e.target.value)} required className={field}>
              {devices.map((d) => (
                <option key={d.id} value={d.id}>
                  {deviceName(d)}
                </option>
              ))}
            </select>
          )}
          <p className="text-xs text-muted">
            {coverage === 'device'
              ? 'A Device Rule covers one Device, and replaces the Room Rules on the same Metric for it.'
              : 'A Room Rule covers every Device in its Rooms.'}
          </p>
        </fieldset>

        {refused && error && (
          <p role="alert" className="text-fire">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <button type="button" onClick={onClose} className={button}>
            Cancel
          </button>
          <button type="submit" disabled={saving} className={primaryButton}>
            {rule ? 'Save' : 'Add rule'}
          </button>
        </div>
      </form>
    </Dialog>
  )
}
