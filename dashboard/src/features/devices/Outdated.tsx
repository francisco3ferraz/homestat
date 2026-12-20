import { useState } from 'react'
import type { Device } from '../../api/client'
import { button } from '../../components/buttons'
import { useHomeData } from '../../home/context'
import { rolloutInProgress } from '../firmware/release'

/** Marks an Outdated Device; nothing for any other. */
export function OutdatedSign({ device }: { device: Device }) {
  if (!device.outdated) return null
  return <span className="rounded-full border border-pend/40 px-2 py-0.5 text-xs text-pend">Outdated</span>
}

/**
 * Updates an online Outdated Device to the Current Release; nothing for any other, or while a Rollout is in progress,
 * when the backend refuses updates.
 */
export function UpdateButton({ device }: { device: Device }) {
  const { releases, updateDevice } = useHomeData()
  const [sending, setSending] = useState(false)
  if (!device.outdated || !device.online || rolloutInProgress(releases)) return null

  async function update() {
    setSending(true)
    await updateDevice(device.id)
    setSending(false)
  }

  return (
    <button type="button" className={button} disabled={sending} onClick={update}>
      Update
    </button>
  )
}
