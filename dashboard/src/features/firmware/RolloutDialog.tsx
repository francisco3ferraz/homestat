import { useId, useState, type FormEvent } from 'react'
import type { FirmwareRelease } from '../../api/client'
import { button, primaryButton } from '../../components/buttons'
import Dialog from '../../components/Dialog'
import { field } from '../../components/fields'
import { useHomeData } from '../../home/context'
import { deviceName } from '../devices/device'

/**
 * Starts a Rollout of a Release on a Test Device picked from the online Devices that report a Release: an offline one
 * would miss the update command, and one that reports none couldn't show it took the Release.
 */
export default function RolloutDialog({ release, onClose }: { release: FirmwareRelease; onClose: () => void }) {
  const { devices = [], error, startRollout } = useHomeData()
  const id = useId()
  const [starting, setStarting] = useState(false)
  const [refused, setRefused] = useState(false)
  const candidates = devices.filter((d) => d.online && d.firmware !== null && d.firmware !== release.version)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setStarting(true)
    const started = await startRollout(release.id, new FormData(event.currentTarget).get('testDeviceId') as string)
    setStarting(false)
    setRefused(!started)
    if (started) onClose()
  }

  return (
    <Dialog title={`Start a Rollout of ${release.version}`} onClose={onClose}>
      <form onSubmit={submit} className="grid gap-4 text-sm">
        <p className="text-muted">
          The Test Device takes {release.version} first. The Rollout passes once it runs it and stays online long enough; then{' '}
          {release.version} is the Current Release.
        </p>
        <div className="grid gap-1.5">
          <label htmlFor={`${id}-device`}>Test Device</label>
          {candidates.length === 0 ? (
            <p className="text-muted">No Device is online and reporting a Firmware Release.</p>
          ) : (
            <select id={`${id}-device`} name="testDeviceId" required className={field}>
              {candidates.map((device) => (
                <option key={device.id} value={device.id}>
                  {deviceName(device)} ({device.firmware})
                </option>
              ))}
            </select>
          )}
        </div>
        {refused && error && (
          <p role="alert" className="text-fire">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <button type="button" onClick={onClose} className={button}>
            Cancel
          </button>
          <button type="submit" disabled={starting || candidates.length === 0} className={primaryButton}>
            Start Rollout
          </button>
        </div>
      </form>
    </Dialog>
  )
}
