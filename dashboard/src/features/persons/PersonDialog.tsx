import { useId, useState, type FormEvent } from 'react'
import type { Person } from '../../api/client'
import { button, primaryButton } from '../../components/buttons'
import Dialog from '../../components/Dialog'
import { field } from '../../components/fields'
import { useHomeData } from '../../home/context'

/** A new Person, or the given one to edit, in a dialog over the list. It stays open, saying why, when the backend refuses the Person. */
export default function PersonDialog({ person, onClose }: { person?: Person; onClose: () => void }) {
  const { rooms = [], error, createPerson, editPerson } = useHomeData()
  const id = useId()
  const [roomIds, setRoomIds] = useState(person?.roomIds ?? [])
  const [saving, setSaving] = useState(false)
  const [refused, setRefused] = useState(false)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const apiKey = (form.get('apiKey') as string).trim()
    const request = {
      name: form.get('name') as string,
      phone: form.get('phone') as string,
      apiKey: apiKey === '' ? null : apiKey,
      isAdmin: form.get('isAdmin') === 'on',
      roomIds,
    }
    setSaving(true)
    const saved = person ? await editPerson(person.id, request) : await createPerson(request)
    setSaving(false)
    setRefused(!saved)
    if (saved) onClose()
  }

  return (
    <Dialog title={person ? `Edit ${person.name}` : 'New Person'} onClose={onClose}>
      <form onSubmit={submit} className="grid gap-4 text-sm">
        <div className="grid gap-4 sm:grid-cols-2">
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-name`}>Name</label>
            <input id={`${id}-name`} name="name" defaultValue={person?.name} required className={field} />
          </div>
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-phone`}>WhatsApp number</label>
            <input
              id={`${id}-phone`}
              name="phone"
              type="tel"
              placeholder="+34 612 345 678"
              defaultValue={person?.phone}
              required
              className={field}
            />
          </div>
          <div className="grid gap-1.5">
            <label htmlFor={`${id}-key`}>CallMeBot API key</label>
            <input
              id={`${id}-key`}
              name="apiKey"
              autoComplete="off"
              placeholder={person ? `keep ${person.apiKeyHint}` : ''}
              required={!person}
              className={field}
            />
          </div>
          <label className="flex items-center gap-2 self-end pb-1.5">
            <input name="isAdmin" type="checkbox" defaultChecked={person?.isAdmin} />
            Admin (also told about system events)
          </label>
        </div>

        <fieldset className="grid gap-2">
          <legend className="mb-1.5">Subscribed to</legend>
          {rooms.length === 0 ? (
            <p className="text-muted">No Rooms yet.</p>
          ) : (
            <div className="flex flex-wrap gap-x-4 gap-y-1.5">
              {rooms.map((room) => (
                <label key={room.id} className="flex items-center gap-2">
                  <input
                    type="checkbox"
                    checked={roomIds.includes(room.id)}
                    onChange={(e) => setRoomIds(e.target.checked ? [...roomIds, room.id] : roomIds.filter((r) => r !== room.id))}
                  />
                  {room.name}
                </label>
              ))}
            </div>
          )}
        </fieldset>

        {refused && error && (
          <p role="alert" className="text-fire">
            {error}
          </p>
        )}
        <div className="flex justify-end gap-2">
          <button type="button" onClick={onClose} className={button}>
            Cancel
          </button>
          <button type="submit" disabled={saving} className={primaryButton}>
            {person ? 'Save' : 'Add Person'}
          </button>
        </div>
      </form>
    </Dialog>
  )
}
