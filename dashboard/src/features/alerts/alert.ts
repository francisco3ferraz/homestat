import type { Alert, Device } from '../../api/client'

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
