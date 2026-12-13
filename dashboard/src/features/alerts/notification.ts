import type { NotificationStatus, NotificationSubject } from '../../api/client'

/** What a Notification about an Alert told, as a word. The rest are system Notifications. */
export const alertSubjects: Partial<Record<NotificationSubject, string>> = {
  'alert-fired': 'Fired',
  'alert-reminder': 'Reminder',
  'alert-resolved': 'Resolved',
}

/** Each delivery status in order, as a word and the colour it is drawn in: only a failure is loud. */
export const notificationStatuses: Record<NotificationStatus, { word: string; className: string }> = {
  queued: { word: 'Queued', className: 'text-muted' },
  retrying: { word: 'Retrying', className: 'text-pend' },
  sent: { word: 'Sent', className: 'text-ok' },
  failed: { word: 'Failed', className: 'font-medium text-fire' },
}
