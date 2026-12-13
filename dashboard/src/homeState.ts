import type { Alert, AlertRule, Device, Metric, MetricConflict, Notification, Person, Reading, Room } from './api/client'

/** The latest Reading of each Metric, by Device ID and then Metric key. */
export type LatestReadings = Record<string, Record<string, Reading>>

export type HomeState = {
  devices?: Device[]
  rooms?: Room[]
  metrics?: Metric[]
  conflicts?: MetricConflict[]
  rules?: AlertRule[]
  /** The Pending and Firing Alerts, and the latest Resolved ones, newest first. */
  alerts?: Alert[]
  persons?: Person[]
  /** The latest Notifications, newest first. */
  notifications?: Notification[]
  readings: LatestReadings
}

export type HomeChange =
  | {
      type: 'loaded'
      devices: Device[]
      rooms: Room[]
      metrics: Metric[]
      conflicts: MetricConflict[]
      rules: AlertRule[]
      alerts: Alert[]
      persons: Person[]
      notifications: Notification[]
      readings: Reading[]
    }
  | { type: 'room'; room: Room }
  | { type: 'person'; person: Person }
  | { type: 'person-deleted'; id: string }
  | { type: 'notification'; notification: Notification }
  | { type: 'room-deleted'; id: string }
  | { type: 'device'; device: Device }
  | { type: 'forgotten'; id: string }
  | { type: 'readings'; readings: Reading[] }
  | { type: 'metric'; metric: Metric }
  | { type: 'conflict-raised'; conflict: MetricConflict }
  | { type: 'conflict-resolved'; conflict: MetricConflict }
  | { type: 'alert'; alert: Alert }
  | { type: 'alert-cancelled'; alert: Alert }
  | { type: 'rule'; rule: AlertRule }
  | { type: 'rule-deleted'; id: string }

export const emptyHome: HomeState = { readings: {} }

export function applyChange(state: HomeState, change: HomeChange): HomeState {
  switch (change.type) {
    case 'loaded':
      return {
        devices: change.devices,
        rooms: change.rooms,
        metrics: change.metrics,
        conflicts: change.conflicts,
        rules: change.rules,
        alerts: change.alerts,
        persons: change.persons,
        notifications: change.notifications,
        readings: addReadings({}, change.readings),
      }
    case 'room':
      return {
        ...state,
        // As the backend lists them: by name, ignoring case.
        rooms: upsert(state.rooms, change.room, (r) => r.id === change.room.id).sort(
          (a, b) => a.name.toLowerCase().localeCompare(b.name.toLowerCase()) || (a.id < b.id ? -1 : 1),
        ),
      }
    case 'person':
      return {
        ...state,
        persons: upsert(state.persons, change.person, (p) => p.id === change.person.id).sort(
          (a, b) => a.name.toLowerCase().localeCompare(b.name.toLowerCase()) || (a.id < b.id ? -1 : 1),
        ),
      }
    case 'person-deleted':
      return {
        ...state,
        persons: state.persons?.filter((p) => p.id !== change.id),
        // A deleted Person's Notifications stay in the log under their name.
        notifications: state.notifications?.map((n) => (n.personId === change.id ? { ...n, personId: null } : n)),
      }
    case 'notification': {
      const notifications = state.notifications ?? []
      return {
        ...state,
        notifications: notifications.some((n) => n.id === change.notification.id)
          ? notifications.map((n) => (n.id === change.notification.id ? change.notification : n))
          : [change.notification, ...notifications],
      }
    }
    case 'room-deleted':
      return { ...state, rooms: state.rooms?.filter((r) => r.id !== change.id) }
    case 'device':
      return { ...state, devices: upsert(state.devices, change.device, (d) => d.id === change.device.id) }
    case 'forgotten': {
      const { [change.id]: _, ...readings } = state.readings
      return {
        ...state,
        devices: state.devices?.filter((d) => d.id !== change.id),
        // The backend drops a forgotten Device's Metric Conflicts along with it.
        conflicts: state.conflicts?.filter((c) => c.deviceId !== change.id),
        readings,
      }
    }
    case 'readings':
      return {
        ...state,
        // The backend counts a Device as seen when its Readings arrive.
        devices: state.devices?.map((d) => {
          const receivedAt = change.readings.find((r) => r.deviceId === d.id)?.receivedAt
          return receivedAt && isLater(receivedAt, d.lastSeenAt) ? { ...d, lastSeenAt: receivedAt } : d
        }),
        readings: addReadings(state.readings, change.readings),
      }
    case 'metric':
      return {
        ...state,
        metrics: upsert(state.metrics, change.metric, (m) => m.key === change.metric.key).sort((a, b) => (a.key < b.key ? -1 : 1)),
      }
    case 'conflict-raised':
      return { ...state, conflicts: upsert(state.conflicts, change.conflict, (c) => sameConflict(c, change.conflict)) }
    case 'conflict-resolved':
      return { ...state, conflicts: state.conflicts?.filter((c) => !sameConflict(c, change.conflict)) }
    case 'alert': {
      const alerts = state.alerts ?? []
      return {
        ...state,
        alerts: alerts.some((a) => a.id === change.alert.id)
          ? alerts.map((a) => (a.id === change.alert.id ? change.alert : a))
          : [change.alert, ...alerts],
      }
    }
    case 'alert-cancelled':
      return { ...state, alerts: state.alerts?.filter((a) => a.id !== change.alert.id) }
    case 'rule':
      return { ...state, rules: upsert(state.rules, change.rule, (r) => r.id === change.rule.id) }
    case 'rule-deleted':
      return { ...state, rules: state.rules?.filter((r) => r.id !== change.id) }
  }
}

/** What a Device is called on screen: an unnamed Device goes by its ID, so Devices can still be told apart. */
export function deviceName(device: Device) {
  return device.name ?? device.id
}

/** The address of a Device's own page. */
export function devicePath(id: string) {
  return `/devices/${encodeURIComponent(id)}`
}

/** The address of an Alert's own page. */
export function alertPath(id: string) {
  return `/alerts/${encodeURIComponent(id)}`
}

/** The Metrics a Device reports, once each, though several of its Sensors may report the same one. */
export function reportedMetrics(device: Device) {
  return device.sensors.flatMap((s) => s.metrics).filter((metric, i, all) => all.findIndex((m) => m.key === metric.key) === i)
}

/** Whether the Device's Readings for the Metric are held, because of an open Metric Conflict. */
export function isHeld(conflicts: MetricConflict[] | undefined, deviceId: string, metric: string) {
  return conflicts?.some((c) => c.deviceId === deviceId && c.metric === metric) ?? false
}

/** A Device's Pending and Firing Alerts. */
export function openAlerts(alerts: Alert[] | undefined, deviceId: string) {
  return (alerts ?? []).filter((a) => a.deviceId === deviceId && a.status !== 'resolved')
}

/**
 * Whether a Firing Alert can't be trusted to be current, because its Device is offline. The backend keeps it Firing,
 * since silence isn't the all-clear.
 */
export function isStale(alert: Alert, devices: Device[] | undefined) {
  return alert.status === 'firing' && devices?.find((d) => d.id === alert.deviceId)?.online === false
}

export const staleHint = 'Still Firing, but its Device is offline, so its latest value is unknown'

function sameConflict(a: MetricConflict, b: MetricConflict) {
  return a.deviceId === b.deviceId && a.metric === b.metric
}

function upsert<T>(items: T[] | undefined, item: T, isSame: (existing: T) => boolean): T[] {
  const list = items ?? []
  return list.some(isSame) ? list.map((existing) => (isSame(existing) ? item : existing)) : [...list, item]
}

function addReadings(latest: LatestReadings, readings: Reading[]): LatestReadings {
  const result = { ...latest }
  for (const reading of readings) {
    const current = result[reading.deviceId]?.[reading.metric]
    if (current && !isLater(reading.receivedAt, current.receivedAt)) continue
    result[reading.deviceId] = { ...result[reading.deviceId], [reading.metric]: reading }
  }
  return result
}

function isLater(time: string, than: string | null) {
  return than === null || Date.parse(time) >= Date.parse(than)
}
