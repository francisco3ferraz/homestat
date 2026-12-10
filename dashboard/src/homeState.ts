import type { Device, Reading, Room } from './api/client'

/** The latest Reading of each Metric, by Device ID and then Metric key. */
export type LatestReadings = Record<string, Record<string, Reading>>

export type HomeState = {
  devices?: Device[]
  rooms?: Room[]
  readings: LatestReadings
}

export type HomeChange =
  | { type: 'loaded'; devices: Device[]; rooms: Room[]; readings: Reading[] }
  | { type: 'device'; device: Device }
  | { type: 'forgotten'; id: string }
  | { type: 'readings'; readings: Reading[] }

export const emptyHome: HomeState = { readings: {} }

export function applyChange(state: HomeState, change: HomeChange): HomeState {
  switch (change.type) {
    case 'loaded':
      return { devices: change.devices, rooms: change.rooms, readings: addReadings({}, change.readings) }
    case 'device': {
      const devices = state.devices ?? []
      const known = devices.some((d) => d.id === change.device.id)
      return {
        ...state,
        devices: known ? devices.map((d) => (d.id === change.device.id ? change.device : d)) : [...devices, change.device],
      }
    }
    case 'forgotten': {
      const { [change.id]: _, ...readings } = state.readings
      return { ...state, devices: state.devices?.filter((d) => d.id !== change.id), readings }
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
  }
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
