import { useState, type FormEvent } from 'react'
import type { Device, FirmwareRelease, FirmwareReleaseState } from '../../api/client'
import { button, primaryButton } from '../../components/buttons'
import PageHeading from '../../components/PageHeading'
import { useHomeData } from '../../home/context'
import { formatTime } from '../../lib/time'
import { deviceName } from '../devices/device'
import { rolloutInProgress } from './release'
import RolloutDialog from './RolloutDialog'

const states: Record<FirmwareReleaseState, string> = {
  'never-rolled-out': 'Never rolled out',
  'rollout-in-progress': 'Rollout in progress',
  passed: 'Passed',
  failed: 'Failed',
}

/** Every Firmware Release, uploaded here from the firmware's build folder, with how its latest Rollout went. */
export default function Releases() {
  const { releases, devices, error, uploadRelease, updateOutdatedDevices } = useHomeData()
  const [rollingOut, setRollingOut] = useState<FirmwareRelease>()
  const [updating, setUpdating] = useState(false)
  const inProgress = rolloutInProgress(releases)
  // An offline one would miss the update command.
  const updatable = devices?.filter((d) => d.outdated && d.online).length ?? 0

  async function updateAll() {
    setUpdating(true)
    await updateOutdatedDevices()
    setUpdating(false)
  }

  async function upload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    if (await uploadRelease(new FormData(form).get('build') as File)) form.reset()
  }

  const uploadForm = (
    <form onSubmit={upload} className="flex items-center gap-2">
      <input
        type="file"
        name="build"
        aria-label="Firmware build"
        accept=".bin"
        required
        className="text-sm text-muted file:mr-3 file:rounded-lg file:border file:border-line file:bg-card file:px-3 file:py-1 file:text-sm file:text-ink"
      />
      <button type="submit" className={primaryButton}>
        Upload
      </button>
    </form>
  )

  return (
    <>
      <PageHeading
        title="Firmware"
        note="Each upload is a Firmware Release: the firmware's build/homestat.bin, built from committed code. Its version is read from the build. A Rollout tries it on one Test Device before it becomes the Current Release."
        action={uploadForm}
      />
      {!inProgress && updatable > 0 && (
        <div className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-line bg-card px-5 py-3 text-sm">
          <p>
            {updatable} online {updatable === 1 ? "Device isn't" : "Devices aren't"} on the Current Release.
          </p>
          <button type="button" className={button} disabled={updating} onClick={updateAll}>
            Update all outdated
          </button>
        </div>
      )}
      {releases === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : (
        <section aria-label="Firmware Releases" className="overflow-hidden rounded-2xl border border-line">
          {releases.length === 0 ? (
            <p className="px-5 py-4 text-sm text-muted">No Firmware Releases yet.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="text-left text-xs text-muted">
                  <tr>
                    <th className="px-5 py-2 font-normal">Version</th>
                    <th className="px-5 py-2 font-normal">Uploaded</th>
                    <th className="px-5 py-2 font-normal">SHA-256</th>
                    <th className="px-5 py-2 font-normal">State</th>
                    <th className="px-5 py-2 font-normal">
                      <span className="sr-only">Actions</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {releases.map((release) => (
                    <tr key={release.id} className="border-t border-line align-top">
                      <td className="px-5 py-2.5 font-medium whitespace-nowrap">
                        {release.version}
                        {release.current && (
                          <span className="ml-2 rounded-full border border-ok/40 px-2 py-0.5 text-xs font-normal text-ok">Current</span>
                        )}
                      </td>
                      <td className="px-5 py-2.5 whitespace-nowrap text-muted tabular-nums">
                        <time dateTime={release.uploadedAt}>{formatTime(release.uploadedAt)}</time>
                      </td>
                      <td className="px-5 py-2.5 font-mono text-muted" title={release.sha256}>
                        {release.sha256.slice(0, 12)}…
                      </td>
                      <td className="min-w-64 px-5 py-2.5">
                        <span className={release.state === 'failed' ? 'font-medium text-fire' : undefined}>{states[release.state]}</span>{' '}
                        <RolloutProgress release={release} devices={devices} />
                      </td>
                      <td className="px-5 py-2.5 text-right">
                        {/* A Release whose Rollout failed is known to be bad; a fixed build is a new upload. The Current
                            Release has passed already; the other Devices are updated to it. */}
                        {!inProgress && release.state !== 'failed' && !release.current && (
                          <button type="button" onClick={() => setRollingOut(release)} className={`${button} whitespace-nowrap`}>
                            Start Rollout
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
      {rollingOut && <RolloutDialog release={rollingOut} onClose={() => setRollingOut(undefined)} />}
    </>
  )
}

/**
 * How a Release's latest Rollout is going, after the word for its state: waiting for its Test Device, running on it
 * since when, passed, or failed and why.
 */
function RolloutProgress({ release, devices }: { release: FirmwareRelease; devices?: Device[] }) {
  const rollout = release.rollout
  if (!rollout) return null
  const device = devices?.find((d) => d.id === rollout.testDeviceId)
  const name = device ? deviceName(device) : rollout.testDeviceId
  let progress
  if (rollout.failedAt)
    progress = rollout.wentBackTo
      ? `${name} went back to ${rollout.wentBackTo}, ${formatTime(rollout.failedAt)}`
      : `it didn't pass in time on ${name}, ${formatTime(rollout.failedAt)}`
  else if (rollout.passedAt) progress = `on ${name}, ${formatTime(rollout.passedAt)}`
  else if (rollout.onReleaseSince) progress = `${name} has run ${release.version} since ${formatTime(rollout.onReleaseSince)}`
  else progress = `waiting for ${name} to run it`
  return <span className="block text-xs text-muted">{progress}</span>
}
