import { useId, useState, type FormEvent } from 'react'
import type { Room } from './api/client'
import { useHomeData } from './shell/homeContext'

// Adding, renaming and deleting Rooms, with the old page's look.
export default function Rooms() {
  const home = useHomeData()
  const { rooms, devices, error } = home

  async function addRoom(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    if (await home.createRoom(new FormData(form).get('name') as string)) form.reset()
  }

  if (rooms === undefined || devices === undefined) return !error && <p className="text-sm text-muted">Loading…</p>

  return (
    <section aria-labelledby="rooms-heading" className="legacy">
      <h1 id="rooms-heading">Rooms</h1>
      <form className="inline-form" onSubmit={addRoom}>
        <input name="name" aria-label="New Room" placeholder="e.g. Kitchen" required />
        <button type="submit">Add Room</button>
      </form>
      {rooms.length === 0 && <p className="hint">No Rooms yet. Add one, then place Devices in it.</p>}
      {rooms.map((room) => (
        <RoomSection key={room.id} room={room} deviceCount={devices.filter((d) => d.roomId === room.id).length} />
      ))}
    </section>
  )
}

function RoomSection({ room, deviceCount }: { room: Room; deviceCount: number }) {
  const home = useHomeData()
  const headingId = useId()
  const [renaming, setRenaming] = useState(false)

  async function rename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (await home.renameRoom(room.id, new FormData(event.currentTarget).get('name') as string)) setRenaming(false)
  }

  function remove() {
    const warning =
      deviceCount === 0
        ? `Delete ${room.name}?`
        : `Delete ${room.name}? Its ${deviceCount === 1 ? 'Device becomes an Unassigned Device' : `${deviceCount} Devices become Unassigned Devices`}.`
    if (confirm(warning)) home.deleteRoom(room.id)
  }

  return (
    <section className="room" aria-labelledby={headingId}>
      <div className="room-head">
        {renaming ? (
          <form className="inline-form" onSubmit={rename}>
            <input name="name" aria-label="Room name" defaultValue={room.name} required autoFocus />
            <button type="submit">Save</button>
            <button type="button" onClick={() => setRenaming(false)}>
              Cancel
            </button>
          </form>
        ) : (
          <>
            <h2 id={headingId}>{room.name}</h2>
            <button type="button" onClick={() => setRenaming(true)}>
              Rename Room
            </button>
            <button type="button" onClick={remove}>
              Delete Room
            </button>
          </>
        )}
      </div>
      <p className="hint">{deviceCount === 0 ? 'No Devices' : deviceCount === 1 ? '1 Device' : `${deviceCount} Devices`}</p>
    </section>
  )
}
