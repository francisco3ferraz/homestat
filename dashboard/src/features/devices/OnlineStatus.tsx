import type { Device } from '../../api/client'
import { timeAgo, useNow } from '../../lib/time'

function Dot({ online }: { online: boolean }) {
  return <span aria-hidden className={`size-1.5 shrink-0 rounded-full ${online ? 'bg-ok' : 'bg-off'}`} />
}

/** A green dot for an online Device, grey for an offline one, with its word for screen readers only. */
export function OnlineDot({ online }: { online: boolean }) {
  return (
    <>
      <Dot online={online} />
      <span className="sr-only">{online ? 'Online' : 'Offline'}</span>
    </>
  )
}

/** When a Device last reported, such as "last seen 5 min ago". */
export function LastSeen({ device }: { device: Device }) {
  const now = useNow()
  return <>{device.lastSeenAt === null ? 'never seen' : `last seen ${timeAgo(device.lastSeenAt, now)}`}</>
}

/** Online, or Offline with when the Device was last seen. */
export default function OnlineStatus({ device }: { device: Device }) {
  return (
    <span className="inline-flex items-center gap-1.5 text-xs whitespace-nowrap text-muted">
      <Dot online={device.online} />
      {device.online ? (
        'Online'
      ) : (
        <span>
          Offline · <LastSeen device={device} />
        </span>
      )}
    </span>
  )
}
