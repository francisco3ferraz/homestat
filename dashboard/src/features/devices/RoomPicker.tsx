import { useState } from 'react'
import type { Device } from '../../api/client'
import { useHomeData } from '../../home/context'

/** Places a Device in a Room, moves it to another, or makes it Unassigned again. */
export default function RoomPicker({ device }: { device: Device }) {
  const { rooms, placeDevice } = useHomeData()
  // The Room just chosen shows until the Device's own change arrives on the stream, instead of the picker snapping back
  // to the old Room in between. It is dropped once the Device has moved, or if the move fails.
  const [move, setMove] = useState<{ from: string | null; to: string | null }>()
  const shown = move && move.from === device.roomId ? move.to : device.roomId

  function choose(roomId: string | null) {
    setMove({ from: device.roomId, to: roomId })
    placeDevice(device.id, roomId).then((ok) => {
      if (!ok) setMove(undefined)
    })
  }

  return (
    <select
      aria-label="Room"
      value={shown ?? ''}
      onChange={(e) => choose(e.target.value || null)}
      className="w-full max-w-48 rounded-lg border border-line bg-card px-2 py-1 text-sm"
    >
      <option value="">Unassigned</option>
      {rooms?.map((room) => (
        <option key={room.id} value={room.id}>
          {room.name}
        </option>
      ))}
    </select>
  )
}
