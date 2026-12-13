import { execFileSync } from 'node:child_process'
import { expect, test } from '@playwright/test'
import { removeLeftovers } from './leftovers.ts'

removeLeftovers({ persons: 'Attention person' })

// The containers of the Compose project scripts/e2e.sh starts.
const container = (service: string) => `homestat-e2e-${service}-1`
const docker = (...args: string[]) => execFileSync('docker', args, { stdio: 'ignore' })

test('a lost broker and a lost database each open System status', async ({ page }) => {
  test.setTimeout(120_000)
  const attention = page.getByRole('region', { name: 'Needs your attention' })
  const broker = attention.getByRole('link', { name: 'The backend lost the MQTT broker: no Readings are arriving' })
  const database = attention.getByRole('link', { name: 'The backend lost the database' })
  const connections = page.getByRole('region', { name: 'Connections' })
  const brokerRow = connections.getByRole('group', { name: 'MQTT broker' })
  const databaseRow = connections.getByRole('group', { name: 'Database' })
  // Loaded before the database goes, which the home can't load without.
  await page.goto('/settings/status')
  await expect(databaseRow).toContainText('Connected')
  await expect(databaseRow).not.toContainText('Disconnected')
  await page
    .getByRole('navigation', { name: 'Main' })
    .getByRole('link', { name: /^Overview/ })
    .click()

  try {
    docker('stop', container('mosquitto'), container('timescaledb'))
    // The backend notices the database within a few seconds, when it next reads it.
    await expect(database).toBeVisible({ timeout: 30_000 })

    await broker.click()
    await expect(page).toHaveURL(/\/settings\/status$/)
    await expect(brokerRow).toContainText('Disconnected')
    await page.goBack()

    await database.click()
    await expect(page).toHaveURL(/\/settings\/status$/)
    await expect(databaseRow).toContainText('Disconnected')
  } finally {
    docker('start', container('timescaledb'), container('mosquitto'))
    // The backend reconnects to both on its own, which the next specs need even when this one failed.
    await page.goto('/settings/status')
    for (const row of [brokerRow, databaseRow]) await expect(row).not.toContainText('Disconnected', { timeout: 60_000 })
  }
})

// The console Notifier never fails, so the stack can't fail a Notification for good: the home loads with a sent one
// marked failed instead.
test('a permanently failed Notification opens the Notification log filtered to failed ones', async ({ page }) => {
  const created = await page.request.post('/api/persons', {
    data: { name: `Attention person ${Date.now()}`, phone: '+34612345678', apiKey: '9081726', isAdmin: false, roomIds: [] },
  })
  expect(created.ok()).toBe(true)
  const person: { id: string } = await created.json()
  expect((await page.request.post(`/api/persons/${person.id}/test-notification`)).ok()).toBe(true)
  // Sent before the page loads, so no later event about it puts its real status back.
  await expect(async () => {
    const sent = await page.request.get('/api/notifications', { params: { personId: person.id, status: 'sent' } })
    expect(await sent.json()).toHaveLength(1)
  }).toPass()

  await page.route(
    (url) => url.pathname === '/api/notifications' && url.search === '',
    async (route) => {
      const notifications: { personId: string | null; status: string }[] = await (await route.fetch()).json()
      await route.fulfill({
        json: notifications.map((notification) =>
          notification.personId === person.id ? { ...notification, status: 'failed' } : notification,
        ),
      })
    },
  )
  await page.goto('/')
  await page.getByRole('region', { name: 'Needs your attention' }).getByRole('link', { name: '1 Notification permanently failed' }).click()

  await expect(page).toHaveURL(/\/alerts\?tab=notifications&status=failed$/)
  await expect(page.getByRole('combobox', { name: /^Status/ })).toHaveValue('failed')
  await expect(page.getByRole('region', { name: 'Notification log' })).toBeVisible()
})
