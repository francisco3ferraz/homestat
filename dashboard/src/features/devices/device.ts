import type { Device, MetricConflict } from '../../api/client'

/** What a Device is called on screen: an unnamed Device goes by its ID, so Devices can still be told apart. */
export function deviceName(device: Device) {
  return device.name ?? device.id
}

/** The address of a Device's own page. */
export function devicePath(id: string) {
  return `/devices/${encodeURIComponent(id)}`
}

/** The Metrics a Device reports, once each, though several of its Sensors may report the same one. */
export function reportedMetrics(device: Device) {
  return device.sensors.flatMap((s) => s.metrics).filter((metric, i, all) => all.findIndex((m) => m.key === metric.key) === i)
}

/** Whether the Device's Readings for the Metric are held, because of an open Metric Conflict. */
export function isHeld(conflicts: MetricConflict[] | undefined, deviceId: string, metric: string) {
  return conflicts?.some((c) => c.deviceId === deviceId && c.metric === metric) ?? false
}
