import { test, type Page } from '@playwright/test'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'

type Named = { id: string; name: string }

/**
 * Removes the Rooms and Persons a spec names with these prefixes, with the Alert Rules in those Rooms, and revives the
 * simulated Kitchen, so a spec starts from the home it expects and leaves it so for the next. Runs before and after each
 * test of the file that calls it; the after hook gets its own time, so it still runs when the test times out.
 */
export function removeLeftovers({ rooms, persons }: { rooms?: string; persons: string }) {
  const remove = async ({ page }: { page: Page }) => {
    // The page's requests carry the logged-in session.
    const request = page.request
    await request.post(`${simulator}/devices/02a0c1000002/revive`)
    const allRooms: Named[] = rooms === undefined ? [] : await (await request.get('/api/rooms')).json()
    const leftRooms = allRooms.filter((r) => rooms !== undefined && r.name.startsWith(rooms))
    const rules: { id: string; roomIds: string[] }[] = await (await request.get('/api/alert-rules')).json()
    for (const rule of rules.filter((r) => r.roomIds.some((id) => leftRooms.some((room) => room.id === id))))
      await request.delete(`/api/alert-rules/${rule.id}`)
    const leftPersons = ((await (await request.get('/api/persons')).json()) as Named[]).filter((p) => p.name.startsWith(persons))
    for (const person of leftPersons) await request.delete(`/api/persons/${person.id}`)
    // Deleting a Room returns its Devices to Unassigned, where the other specs expect to find the Kitchen.
    for (const room of leftRooms) await request.delete(`/api/rooms/${room.id}`)
  }
  test.beforeEach(remove)
  test.afterEach(remove)
}
