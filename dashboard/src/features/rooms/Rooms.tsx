import { useState, type FormEvent } from 'react'
import type { Person, Room } from '../../api/client'
import { button, dangerButton, primaryButton } from '../../components/buttons'
import { field } from '../../components/fields'
import PageHeading from '../../components/PageHeading'
import { useHomeData } from '../../home/context'

/** Every Room, each with its Devices counted and who hears about it, added, renamed and deleted here. */
export default function Rooms() {
  const { rooms, devices, persons, error, createRoom } = useHomeData()

  async function addRoom(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    if (await createRoom(new FormData(form).get('name') as string)) form.reset()
  }

  const addForm = (
    <form onSubmit={addRoom} className="flex gap-2">
      <input name="name" aria-label="New Room" placeholder="e.g. Kitchen" required className={field} />
      <button type="submit" className={primaryButton}>
        Add Room
      </button>
    </form>
  )

  return (
    <>
      <PageHeading title="Rooms" note="Places in the home, and who hears about each." action={addForm} />
      {rooms === undefined || devices === undefined || persons === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : rooms.length === 0 ? (
        <p className="text-sm text-muted">No Rooms yet. Add one, then place Devices in it.</p>
      ) : (
        <div className="flex flex-col gap-3">
          {rooms.map((room) => (
            <RoomRow key={room.id} room={room} deviceCount={devices.filter((d) => d.roomId === room.id).length} persons={persons} />
          ))}
        </div>
      )}
    </>
  )
}

function RoomRow({ room, deviceCount, persons }: { room: Room; deviceCount: number; persons: Person[] }) {
  const { renameRoom, deleteRoom, setRoomSubscribers } = useHomeData()
  const [renaming, setRenaming] = useState(false)
  const saved = persons.filter((p) => p.roomIds.includes(room.id)).map((p) => p.id)
  // The list last sent, shown until the home catches up. Each change sends the whole list, so the toggles wait: a
  // change built on the old list would undo the one before it. Once the backend has taken the list, the home's next
  // change to the Persons (their events, or the reload every change ends with) is the catching up, even if another tab
  // changed the Room meanwhile.
  const [pending, setPending] = useState<{ personIds: string[]; savedOver?: Person[] }>()
  if (pending && (sameIds(pending.personIds, saved) || (pending.savedOver && pending.savedOver !== persons))) setPending(undefined)
  const subscribers = pending?.personIds ?? saved

  async function rename(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (await renameRoom(room.id, new FormData(event.currentTarget).get('name') as string)) setRenaming(false)
  }

  function remove() {
    const warning =
      deviceCount === 0
        ? `Delete ${room.name}?`
        : `Delete ${room.name}? Its ${deviceCount === 1 ? 'Device becomes an Unassigned Device' : `${deviceCount} Devices become Unassigned Devices`}.`
    if (confirm(warning)) deleteRoom(room.id)
  }

  async function toggle(person: Person) {
    const personIds = subscribers.includes(person.id) ? subscribers.filter((id) => id !== person.id) : [...subscribers, person.id]
    setPending({ personIds })
    // The Persons as they were when the change was sent: if they have changed by the time it is taken, the home has
    // already heard about it.
    if (await setRoomSubscribers(room.id, personIds)) setPending({ personIds, savedOver: persons })
    else setPending(undefined)
  }

  return (
    <section aria-label={room.name} className="flex flex-wrap items-center gap-x-6 gap-y-3 rounded-2xl border border-line px-5 py-4">
      <div className="w-48 min-w-0">
        {renaming ? (
          <form onSubmit={rename} className="flex flex-wrap gap-2">
            <input name="name" aria-label="Room name" defaultValue={room.name} required autoFocus className={`${field} w-full`} />
            <button type="submit" className={primaryButton}>
              Save
            </button>
            <button type="button" onClick={() => setRenaming(false)} className={button}>
              Cancel
            </button>
          </form>
        ) : (
          <h2 className="truncate font-medium">{room.name}</h2>
        )}
        <div className="text-sm text-muted">
          {deviceCount === 0 ? 'No Devices' : deviceCount === 1 ? '1 Device' : `${deviceCount} Devices`}
        </div>
      </div>

      <div className="flex min-w-0 flex-1 flex-wrap items-center gap-1.5">
        <span className="mr-1 text-xs text-muted">Subscribers</span>
        {persons.length === 0 && <span className="text-sm text-muted">No Persons yet.</span>}
        {persons.map((person) => {
          const on = subscribers.includes(person.id)
          return (
            <button
              key={person.id}
              type="button"
              aria-pressed={on}
              disabled={pending !== undefined}
              onClick={() => toggle(person)}
              className={`rounded-lg border px-2.5 py-0.5 text-sm disabled:opacity-60 ${
                on ? 'border-ink/20 bg-sunk text-ink' : 'border-dashed border-line text-muted hover:text-ink'
              }`}
            >
              <span aria-hidden>{on ? '✓ ' : '+ '}</span>
              {person.name}
            </button>
          )
        })}
        {subscribers.length === 0 && <span className="text-sm text-pend">Nobody hears about this Room</span>}
      </div>

      {!renaming && (
        <div className="flex gap-2">
          <button type="button" onClick={() => setRenaming(true)} className={button}>
            Rename
          </button>
          <button type="button" onClick={remove} className={dangerButton}>
            Delete Room
          </button>
        </div>
      )}
    </section>
  )
}

function sameIds(a: string[], b: string[]) {
  return a.length === b.length && a.every((id) => b.includes(id))
}
