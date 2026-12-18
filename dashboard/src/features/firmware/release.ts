import type { FirmwareRelease } from '../../api/client'

/** Whether a Rollout is in progress: until it ends, no other can start and no Outdated Device can be updated. */
export function rolloutInProgress(releases: FirmwareRelease[] | undefined) {
  return releases?.some((r) => r.state === 'rollout-in-progress') ?? false
}
