import { expect, test } from '@playwright/test'
import { removeLeftovers } from './leftovers.ts'

removeLeftovers({ persons: 'Status person' })

test('System status shows the backend connected to the broker and the database', async ({ page }) => {
  await page.goto('/')
  const sidebar = page.getByRole('navigation', { name: 'Main' })
  await sidebar.getByRole('link', { name: 'Settings' }).click()
  await sidebar.getByRole('link', { name: 'System status' }).click()
  await expect(page).toHaveURL(/\/settings\/status$/)

  const connections = page.getByRole('region', { name: 'Connections' })
  for (const name of ['MQTT broker', 'Database']) {
    const row = connections.getByRole('group', { name })
    await expect(row).toContainText('Connected')
    await expect(row).not.toContainText('Disconnected')
  }
  await expect(page.getByRole('region', { name: 'Backend' }).getByRole('group', { name: 'Version' })).toHaveText(/^Version\s*\S+/)
  const ingestion = page.getByRole('region', { name: 'Ingestion' })
  // Counted from the Readings this page has seen arrive, so there's no figure until it has watched for a minute.
  await expect(ingestion.getByRole('group', { name: 'Readings per minute' })).toHaveText(/—$/)
  // On a fresh stack the simulator may not have reported yet; it does every 30 seconds.
  await expect(ingestion.getByRole('group', { name: 'Last Reading' })).not.toContainText('None yet', { timeout: 60_000 })
})

test('System status follows a delivered Notification without reloading', async ({ page }) => {
  const created = await page.request.post('/api/persons', {
    data: { name: `Status person ${Date.now()}`, phone: '+34612345678', apiKey: '9081726', isAdmin: false, roomIds: [] },
  })
  expect(created.ok()).toBe(true)
  const person: { id: string } = await created.json()
  await page.goto('/settings/status')
  const lastDelivered = page.getByRole('region', { name: 'Notification queue' }).getByRole('group', { name: 'Last delivered' })
  await expect(lastDelivered).toBeVisible()
  // Another spec may have delivered one already, so the exact time it shows is what must move.
  const time = lastDelivered.locator('time')
  const before = (await time.count()) > 0 ? await time.getAttribute('datetime') : null

  expect((await page.request.post(`/api/persons/${person.id}/test-notification`)).ok()).toBe(true)

  await expect(time).not.toHaveAttribute('datetime', before ?? '')
  await expect(lastDelivered).toContainText('just now')
})
