import type { Device, Metric, MetricConflict, Notification } from '../../api/client'
import { deviceName, devicePath } from '../devices/device'
import { describeUnit } from '../../lib/units'

/** Something waiting on the Admin, and where it is resolved. */
export type AttentionItem = { key: string; tone: 'fire' | 'pend' | 'info'; text: string; to: string }

type Sources = { devices?: Device[]; conflicts?: MetricConflict[]; metrics?: Metric[]; notifications?: Notification[] }

/**
 * Everything waiting on the Admin, most severe first. Offline Devices and Firing Alerts aren't listed: the Room cards
 * and the Alerts badge already show them.
 */
export function attentionItems({ devices, conflicts, metrics, notifications }: Sources): AttentionItem[] {
  const items: AttentionItem[] = []

  // Counted among the latest Notifications the home holds, which is where the Admin can see them.
  const failed = notifications?.filter((n) => n.status === 'failed').length ?? 0
  if (failed > 0) {
    items.push({
      key: 'failed',
      tone: 'fire',
      text: `${count(failed, 'Notification')} permanently failed`,
      to: '/alerts?tab=notifications&status=failed',
    })
  }

  for (const conflict of conflicts ?? []) {
    const device = devices?.find((d) => d.id === conflict.deviceId)
    const metric = metrics?.find((m) => m.key === conflict.metric)
    items.push({
      key: `conflict/${conflict.deviceId}/${conflict.metric}`,
      tone: 'pend',
      text: `Metric Conflict on ${device ? deviceName(device) : conflict.deviceId}: ${metric?.name ?? conflict.metric} announced in ${describeUnit(conflict.unit, conflict.kind)}`,
      to: devicePath(conflict.deviceId),
    })
  }

  const unassigned = devices?.filter((d) => d.roomId === null).length ?? 0
  if (unassigned > 0) {
    items.push({
      key: 'unassigned',
      tone: 'info',
      text: `${count(unassigned, 'Unassigned Device')} waiting to be placed`,
      to: '/devices?filter=unassigned',
    })
  }

  return items
}

function count(n: number, noun: string) {
  return `${n} ${noun}${n === 1 ? '' : 's'}`
}
