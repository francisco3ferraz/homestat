import { useState } from 'react'
import type { Person } from '../../api/client'
import { button, dangerButton, primaryButton } from '../../components/buttons'
import PageHeading from '../../components/PageHeading'
import { useHomeData } from '../../home/context'
import PersonDialog from './PersonDialog'

type Editing = { person?: Person }

/** Everyone told on WhatsApp, with their Rooms, added, edited, deleted and sent a test Notification here. */
export default function Persons() {
  const { persons, rooms, error, sendTestNotification, deletePerson } = useHomeData()
  const [editing, setEditing] = useState<Editing>()

  return (
    <>
      <PageHeading
        title="Persons"
        note="People told on WhatsApp about the Rooms they are subscribed to. Each must first message CallMeBot to get their own API key; send them a test Notification to check it works. Admins also hear about system events, such as a Device going offline."
        action={
          <button type="button" onClick={() => setEditing({})} className={`${primaryButton} h-10 rounded-xl px-4`}>
            Add Person
          </button>
        }
      />
      {persons === undefined || rooms === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : (
        <section aria-label="Persons" className="overflow-hidden rounded-2xl border border-line">
          {persons.length === 0 ? (
            <p className="px-5 py-4 text-sm text-muted">No Persons yet.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="text-left text-xs text-muted">
                  <tr>
                    <th className="px-5 py-2 font-normal">Name</th>
                    <th className="px-5 py-2 font-normal">Phone</th>
                    <th className="px-5 py-2 font-normal">CallMeBot key</th>
                    <th className="px-5 py-2 font-normal">Subscribed Rooms</th>
                    <th className="px-5 py-2 font-normal">
                      <span className="sr-only">Actions</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {persons.map((person) => {
                    const subscribed = rooms.filter((r) => person.roomIds.includes(r.id)).map((r) => r.name)
                    return (
                      <tr key={person.id} className="border-t border-line">
                        <td className="px-5 py-2.5">
                          <span className="font-medium">{person.name}</span>
                          {person.isAdmin && (
                            <span className="ml-2 inline-flex items-center rounded-md border border-line px-1.5 text-xs text-muted">
                              Admin
                            </span>
                          )}
                        </td>
                        <td className="px-5 py-2.5 whitespace-nowrap text-muted tabular-nums">{person.phone}</td>
                        <td className="px-5 py-2.5 font-mono text-muted">{person.apiKeyHint}</td>
                        <td className="px-5 py-2.5">
                          {subscribed.length === 0 ? <span className="text-muted">none</span> : subscribed.join(', ')}
                        </td>
                        <td className="px-5 py-2.5">
                          <div className="flex justify-end gap-2 whitespace-nowrap">
                            <button type="button" onClick={() => sendTestNotification(person.id)} className={button}>
                              Send test
                            </button>
                            <button type="button" onClick={() => setEditing({ person })} className={button}>
                              Edit
                            </button>
                            <button
                              type="button"
                              onClick={() =>
                                confirm(`Delete ${person.name}? Their Notifications stay in the log.`) && deletePerson(person.id)
                              }
                              className={dangerButton}
                            >
                              Delete
                            </button>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {editing && <PersonDialog person={editing.person} onClose={() => setEditing(undefined)} />}
    </>
  )
}
