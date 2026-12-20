import { expect, test } from '@playwright/test'
import { removeLeftovers } from './leftovers.ts'

// Runs against the shared Compose stack, whose console Notifier logs each WhatsApp instead of sending it.
removeLeftovers({ persons: 'Test person' })

test('a test Notification to a new Person shows as sent in the Notification log', async ({ page }) => {
  const name = `Test person ${Date.now()}`
  page.on('dialog', (dialog) => dialog.accept())
  await page.goto('/settings/persons')

  const persons = page.getByRole('region', { name: 'Persons' })
  await page.getByRole('button', { name: 'Add Person' }).click()
  const form = page.getByRole('dialog', { name: 'New Person' })
  await form.getByLabel('Name').fill(name)
  await form.getByLabel('WhatsApp number').fill('+34 612 345 678')
  await form.getByLabel('CallMeBot API key').fill('9081726')
  await form.getByRole('button', { name: 'Add Person' }).click()
  await expect(form).toHaveCount(0)
  const person = persons.getByRole('row').filter({ hasText: name })
  await expect(person.getByRole('cell', { name: '+34612345678' })).toBeVisible()
  await expect(person.getByRole('cell', { name: '••••26' })).toBeVisible()
  await expect(person.getByRole('cell', { name: 'none' })).toBeVisible()

  // Editing keeps the API key when it is left empty, and the Admin flag shows in the list.
  await person.getByRole('button', { name: 'Edit' }).click()
  const edit = page.getByRole('dialog', { name: `Edit ${name}` })
  await edit.getByLabel(/^Admin/).check()
  await edit.getByRole('button', { name: 'Save' }).click()
  await expect(edit).toHaveCount(0)
  await expect(person).toContainText('Admin')
  await expect(person.getByRole('cell', { name: '••••26' })).toBeVisible()

  // Sending is the one request: what it changes arrives on the event stream, so the home isn't loaded again.
  const requests: string[] = []
  page.on('request', (r) => {
    if (new URL(r.url()).pathname.startsWith('/api/')) requests.push(`${r.method()} ${new URL(r.url()).pathname}`)
  })
  const sent = page.waitForResponse((r) => r.url().endsWith('/test-notification'))
  await person.getByRole('button', { name: 'Send test' }).click()
  await sent
  // A reload would start as soon as the answer came; the open event stream never lets the network go idle.
  await page.waitForTimeout(1000)
  expect(requests).toEqual([expect.stringMatching(/^POST \/api\/persons\/[^/]+\/test-notification$/)])

  await page.goto('/alerts?tab=notifications')
  await page.getByRole('combobox', { name: /^Person/ }).selectOption({ label: name })
  const row = page.getByRole('region', { name: 'Notification log' }).getByRole('row').filter({ hasText: name })
  await expect(row).toContainText('Sent')
  await expect(row).toContainText(`System · Homestat test: ${name}`)

  await page.goto('/settings/persons')
  await person.getByRole('button', { name: 'Delete' }).click()
  await expect(person).toHaveCount(0)
})
