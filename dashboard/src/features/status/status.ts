import type { SystemStatus } from '../../api/client'

export const systemStatusPath = '/settings/status'

/** Whether the backend has lost the broker or the database: then nothing in the home is being watched. */
export function connectionLost(status: SystemStatus | undefined) {
  return status !== undefined && (!status.broker.connected || !status.database.connected)
}
