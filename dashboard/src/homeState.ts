import type { Device, Metric, MetricConflict, Reading, Room } from './api/client'

/** The latest Reading of each Metric, by Device ID and then Metric key. */
export type LatestReadings = Record<string, Record<string, Reading>>

export type HomeState = {
  devices?: Device[]
  rooms?: Room[]
  metrics?: Metric[]
  conflicts?: MetricConflict[]
  readings: LatestReadings
}

export type HomeChange =
  | {
      type: 'loaded'
      devices: Device[]
      rooms: Room[]
      metrics: Metric[]
      conflicts: MetricConflict[]
      readings: Reading[]
    }
  | { type: 'device'; device: Device }
  | { type: 'forgotten'; id: string }
  | { type: 'readings'; readings: Reading[] }
  | { type: 'metric'; metric: Metric }
  | { type: 'conflict-raised'; conflict: MetricConflict }
  | { type: 'conflict-resolved'; conflict: MetricConflict }

export const emptyHome: HomeState = { readings: {} }

export function applyChange(state: HomeState, change: HomeChange): HomeState {
  switch (change.type) {
    case 'loaded':
      return {
        devices: change.devices,
        rooms: change.rooms,
        metrics: change.metrics,
        conflicts: change.conflicts,
        readings: addReadings({}, change.readings),
      }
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
        metrics: upsert(state.metrics, change.metric, (m) => m.key === change.metric.key).sort((a, b) =>
          a.key < b.key ? -1 : 1,
        ),
      }
    case 'conflict-raised':
      return { ...state, conflicts: upsert(state.conflicts, change.conflict, (c) => sameConflict(c, change.conflict)) }
    case 'conflict-resolved':
      return { ...state, conflicts: state.conflicts?.filter((c) => !sameConflict(c, change.conflict)) }
  }
}

/** Whether the Device's Readings for the Metric are held, because of an open Metric Conflict. */
export function isHeld(conflicts: MetricConflict[] | undefined, deviceId: string, metric: string) {
  return conflicts?.some((c) => c.deviceId === deviceId && c.metric === metric) ?? false
}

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
