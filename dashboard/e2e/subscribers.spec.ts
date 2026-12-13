import { expect, test } from '@playwright/test'
import { removeLeftovers } from './leftovers.ts'

// Runs against the shared Compose stack, so it uses its own Room and Persons.
removeLeftovers({ rooms: 'Subscribed room', persons: 'Subscriber' })

test('a Room’s subscribers are set from the Room and show on each Person', async ({ page }) => {
  const stamp = Date.now()
  const roomName = `Subscribed room ${stamp}`
  const mum = `Subscriber Mum ${stamp}`
  const dad = `Subscriber Dad ${stamp}`
  for (const name of [mum, dad])
    expect((await page.request.post('/api/persons', { data: { name, phone: '+34612345678', apiKey: '9081726' } })).ok()).toBe(true)
  expect((await page.request.post('/api/rooms', { data: { name: `${roomName} draft` } })).ok()).toBe(true)

  await page.goto('/settings/rooms')
  const draft = page.getByRole('region', { name: `${roomName} draft` })
  await draft.getByRole('button', { name: 'Rename' }).click()
  await draft.getByLabel('Room name').fill(roomName)
  await draft.getByRole('button', { name: 'Save' }).click()
  const room = page.getByRole('region', { name: roomName })
  await expect(room).toContainText('No Devices')
  await expect(room).toContainText('Nobody hears about this Room')

  await room.getByRole('button', { name: mum, pressed: false }).click()
  await expect(room.getByRole('button', { name: mum, pressed: true })).toBeVisible()
  await room.getByRole('button', { name: dad, pressed: false }).click()
  await expect(room.getByRole('button', { name: dad, pressed: true })).toBeVisible()
  await expect(room).not.toContainText('Nobody hears about this Room')

  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Persons' }).click()
  const persons = page.getByRole('region', { name: 'Persons' })
  await expect(persons.getByRole('row').filter({ hasText: mum })).toContainText(roomName)
  await expect(persons.getByRole('row').filter({ hasText: dad })).toContainText(roomName)

  // Taking Mum off leaves Dad subscribed.
  await page.goBack()
  await room.getByRole('button', { name: mum, pressed: true }).click()
  await expect(room.getByRole('button', { name: mum, pressed: false })).toBeVisible()
  await page.goForward()
  await expect(persons.getByRole('row').filter({ hasText: mum })).not.toContainText(roomName)
  await expect(persons.getByRole('row').filter({ hasText: dad })).toContainText(roomName)
})
