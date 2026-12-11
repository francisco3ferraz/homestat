import { useState, type FormEvent } from 'react'
import type { Person, PersonRequest, Room } from './api/client'
import type { Home } from './useHome'

type Props = {
  persons: Person[]
  rooms: Room[]
  home: Home
}

export default function Persons({ persons, rooms, home }: Props) {
  const [adding, setAdding] = useState(false)

  return (
    <section aria-labelledby="persons-heading">
      <h1 id="persons-heading">Persons</h1>
      <p className="hint">
        People told on WhatsApp about the Rooms they are subscribed to. Each must first message CallMeBot to get their own
        API key; send them a test Notification to check it works.
      </p>
      {adding ? (
        <PersonForm
          rooms={rooms}
          submitLabel="Add Person"
          onCancel={() => setAdding(false)}
          onSubmit={async (person) => (await home.createPerson(person)) && setAdding(false)}
        />
      ) : (
        <button type="button" onClick={() => setAdding(true)}>
          New Person
        </button>
      )}
      {persons.length === 0 ? (
        <p className="hint">No Persons yet.</p>
      ) : (
        <ul className="person-list">
          {persons.map((person) => (
            <PersonItem key={person.id} person={person} rooms={rooms} home={home} />
          ))}
        </ul>
      )}
    </section>
  )
}

function PersonItem({ person, rooms, home }: { person: Person; rooms: Room[]; home: Home }) {
  const [editing, setEditing] = useState(false)

  if (editing) {
    return (
      <li className="person">
        <PersonForm
          person={person}
          rooms={rooms}
          submitLabel="Save"
          onCancel={() => setEditing(false)}
          onSubmit={async (edited) => (await home.editPerson(person.id, edited)) && setEditing(false)}
        />
      </li>
    )
  }

  const subscribed = person.roomIds.map((id) => rooms.find((r) => r.id === id)?.name).filter(Boolean)
  return (
    <li className="person" aria-label={person.name}>
      <span className="person-name">{person.name}</span>
      {person.isAdmin && <span className="badge">Admin</span>}
      <span className="meta">
        {person.phone} · key {person.apiKeyHint} ·{' '}
        {subscribed.length === 0 ? 'no Subscriptions' : `subscribed to ${subscribed.join(', ')}`}
      </span>
      <button type="button" onClick={() => home.sendTestNotification(person.id)}>
        Send test Notification
      </button>
      <button type="button" onClick={() => setEditing(true)}>
        Edit
      </button>
      <button type="button" onClick={() => confirm(`Delete ${person.name}? Their Notifications stay in the log.`) && home.deletePerson(person.id)}>
        Delete
      </button>
    </li>
  )
}

type FormProps = {
  person?: Person
  rooms: Room[]
  submitLabel: string
  onSubmit: (person: PersonRequest) => void
  onCancel: () => void
}

function PersonForm({ person, rooms, submitLabel, onSubmit, onCancel }: FormProps) {
  const [roomIds, setRoomIds] = useState(person?.roomIds ?? [])

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const apiKey = (form.get('apiKey') as string).trim()
    onSubmit({
      name: form.get('name') as string,
      phone: form.get('phone') as string,
      apiKey: apiKey === '' ? null : apiKey,
      isAdmin: form.get('isAdmin') === 'on',
      roomIds,
    })
  }

  return (
    <form className="rule-form" onSubmit={submit} aria-label={person ? `Edit ${person.name}` : 'New Person'}>
      <label>
        Name <input name="name" defaultValue={person?.name} required />
      </label>
      <label>
        WhatsApp number <input name="phone" type="tel" placeholder="+34 612 345 678" defaultValue={person?.phone} required />
      </label>
      <label>
        CallMeBot API key{' '}
        <input
          name="apiKey"
          autoComplete="off"
          placeholder={person ? `keep ${person.apiKeyHint}` : ''}
          required={!person}
        />
      </label>
      <label>
        <input name="isAdmin" type="checkbox" defaultChecked={person?.isAdmin} /> Admin (also told about offline Devices)
      </label>
      <fieldset>
        <legend>Subscribed to</legend>
        {rooms.length === 0 ? (
          <p className="hint">No Rooms yet.</p>
        ) : (
          rooms.map((room) => (
            <label key={room.id}>
              <input
                type="checkbox"
                checked={roomIds.includes(room.id)}
                onChange={(e) => setRoomIds(e.target.checked ? [...roomIds, room.id] : roomIds.filter((r) => r !== room.id))}
              />{' '}
              {room.name}
            </label>
          ))
        )}
      </fieldset>
      <div className="inline-form">
        <button type="submit">{submitLabel}</button>
        <button type="button" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  )
}
