import type { FormEvent } from 'react'
import type { FirmwareReleaseState } from '../../api/client'
import { primaryButton } from '../../components/buttons'
import PageHeading from '../../components/PageHeading'
import { useHomeData } from '../../home/context'
import { formatTime } from '../../lib/time'

const states: Record<FirmwareReleaseState, string> = {
  'never-rolled-out': 'Never rolled out',
}

/** Every Firmware Release, uploaded here from the firmware's build folder. */
export default function Releases() {
  const { releases, error, uploadRelease } = useHomeData()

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
        note="Each upload is a Firmware Release: the firmware's build/homestat.bin, built from committed code. Its version is read from the build."
        action={uploadForm}
      />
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
                  </tr>
                </thead>
                <tbody>
                  {releases.map((release) => (
                    <tr key={release.id} className="border-t border-line">
                      <td className="px-5 py-2.5 font-medium">{release.version}</td>
                      <td className="px-5 py-2.5 whitespace-nowrap text-muted tabular-nums">
                        <time dateTime={release.uploadedAt}>{formatTime(release.uploadedAt)}</time>
                      </td>
                      <td className="px-5 py-2.5 font-mono text-muted" title={release.sha256}>
                        {release.sha256.slice(0, 12)}…
                      </td>
                      <td className="px-5 py-2.5">{states[release.state]}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
    </>
  )
}
