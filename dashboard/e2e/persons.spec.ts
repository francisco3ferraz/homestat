import { expect, test } from '@playwright/test'
import { removeLeftovers } from './leftovers.ts'

// Runs against the shared Compose stack, whose console Notifier logs each WhatsApp instead of sending it.
removeLeftovers({ persons: 'Test person' })

test('a test Notification to a new Person shows as sent in the Notification log', async ({ page }) => {
  const name = `Test person ${Date.now()}`
  page.on('dialog', (dialog) => dialog.accept())
  await page.goto('/')

  const persons = page.getByRole('region', { name: 'Persons' })
  await persons.getByRole('button', { name: 'New Person' }).click()
  const form = persons.getByRole('form', { name: 'New Person' })
  await form.getByLabel('Name').fill(name)
  await form.getByLabel('WhatsApp number').fill('+34 612 345 678')
  await form.getByLabel('CallMeBot API key').fill('9081726')
  await form.getByRole('button', { name: 'Add Person' }).click()
  const person = persons.getByRole('listitem', { name })
  await expect(person).toContainText('+34612345678 · key ••••26 · no Subscriptions')

  await person.getByRole('button', { name: 'Send test Notification' }).click()

  await page.goto('/alerts?tab=notifications')
  await page.getByRole('combobox', { name: /^Person/ }).selectOption({ label: name })
  const row = page.getByRole('region', { name: 'Notification log' }).getByRole('row').filter({ hasText: name })
  await expect(row).toContainText('Sent')
  await expect(row).toContainText(`System · Homestat test: ${name}`)

  await page.goto('/')
  await person.getByRole('button', { name: 'Delete' }).click()
  await expect(person).toHaveCount(0)
})
