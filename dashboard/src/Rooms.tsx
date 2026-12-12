import { useId, useState, type FormEvent } from 'react'
import type { Device, Room } from './api/client'
import DeviceCard from './DeviceCard'
import { isStale, openAlerts } from './homeState'
import type { Home } from './useHome'

type Props = {
  devices: Device[]
  rooms: Room[]
  home: Home
}

export default function Rooms({ devices, rooms, home }: Props) {
  async function addRoom(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    if (await home.createRoom(new FormData(form).get('name') as string)) form.reset()
  }

  return (
    <section aria-labelledby="rooms-heading">
      <h1 id="rooms-heading">Rooms</h1>
      <form className="inline-form" onSubmit={addRoom}>
        <input name="name" aria-label="New Room" placeholder="e.g. Kitchen" required />
        <button type="submit">Add Room</button>
      </form>
      {rooms.length === 0 && <p className="hint">No Rooms yet. Add one, then place Devices in it.</p>}
      {rooms.map((room) => (
        <RoomSection
          key={room.id}
          room={room}
          devices={devices.filter((d) => d.roomId === room.id)}
          rooms={rooms}
          home={home}
        />
      ))}
    </section>
  )
}

function RoomSection({ room, devices, rooms, home }: { room: Room } & Props) {
  const headingId = useId()
  const [renaming, setRenaming] = useState(false)
  const firingAlerts = devices.flatMap((d) => openAlerts(home.alerts, d.id)).filter((a) => a.status === 'firing')
  const firing = firingAlerts.length
  const stale = firingAlerts.filter((a) => isStale(a, devices)).length

  async function rename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (await home.renameRoom(room.id, new FormData(event.currentTarget).get('name') as string)) setRenaming(false)
  }

  function remove() {
    const warning =
      devices.length === 0
        ? `Delete ${room.name}?`
        : `Delete ${room.name}? Its ${devices.length === 1 ? 'Device becomes an Unassigned Device' : `${devices.length} Devices become Unassigned Devices`}.`
    if (confirm(warning)) home.deleteRoom(room.id)
  }

  return (
    <section className={firing > 0 ? 'room alerting' : 'room'} aria-labelledby={headingId}>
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
            {firing > 0 && (
              <span className="badge alerting">
                {firing === 1 ? '1 Firing Alert' : `${firing} Firing Alerts`}
                {stale > 0 && ` (${stale} stale)`}
              </span>
            )}
            <button type="button" onClick={() => setRenaming(true)}>
              Rename Room
            </button>
            <button type="button" onClick={remove}>
              Delete Room
            </button>
          </>
        )}
      </div>
      {devices.length === 0 ? (
        <p className="hint">No Devices here yet.</p>
      ) : (
        <ul className="devices">
          {devices.map((device) => (
            <DeviceCard key={device.id} device={device} rooms={rooms} home={home} />
          ))}
        </ul>
      )}
    </section>
  )
}
