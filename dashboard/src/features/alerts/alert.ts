import type { Alert, Device, Room } from '../../api/client'
import { deviceName } from '../devices/device'

/** Where an Alert happened, by name: the Room its Device was in then, or Unassigned, and the Device. */
export function describeWhere(alert: Alert, devices: Device[] | undefined, rooms: Room[] | undefined) {
  const device = devices?.find((d) => d.id === alert.deviceId)
  const room = alert.roomId === null ? 'Unassigned' : (rooms?.find((r) => r.id === alert.roomId)?.name ?? 'a deleted Room')
  return { room, device: device ? deviceName(device) : alert.deviceId }
}

/** The address of an Alert's own page. */
export function alertPath(id: string) {
  return `/alerts/${encodeURIComponent(id)}`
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
