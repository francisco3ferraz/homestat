import { expect, test, type APIRequestContext } from '@playwright/test'
import { removeLeftovers } from './leftovers.ts'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'
const kitchen = '02a0c1000002'

// Sets up the home over REST, since what is under test is the Alert's page. Removing its Room afterwards puts the
// simulated Kitchen back to Unassigned.
removeLeftovers({ rooms: 'Alert detail room', persons: 'Alert detail person' })

test('an Alert opened by its URL shows its timeline and the Notifications it sent, and follows it as it resolves', async ({ page }) => {
  test.setTimeout(90_000)
  const api = page.request
  const roomName = `Alert detail room ${Date.now()}`
  const personName = `Alert detail person ${Date.now()}`
  const room = await created(api, '/api/rooms', { name: roomName })
  expect((await api.put(`/api/devices/${kitchen}/room`, { data: { roomId: room.id } })).ok()).toBe(true)
  await created(api, '/api/persons', {
    name: personName,
    phone: '+34 612 345 678',
    apiKey: '9081726',
    isAdmin: false,
    roomIds: [room.id],
  })
  const rule = await created(api, '/api/alert-rules', {
    metric: 'gas',
    roomIds: [room.id],
    condition: { operator: 'is-yes' },
    sustainSeconds: 0,
  })
  expect((await api.post(`${simulator}/devices/${kitchen}/metrics/gas/anomaly`, { data: { value: true, duration: '2m' } })).ok()).toBe(true)

  let alertId = ''
  await expect(async () => {
    const alerts: { id: string; ruleId: string; status: string }[] = await (await api.get('/api/alerts')).json()
    alertId = alerts.find((a) => a.ruleId === rule.id && a.status === 'firing')?.id ?? ''
    expect(alertId).not.toBe('')
  }).toPass({ timeout: 30_000 })

  await page.goto(`/alerts/${alertId}`)
  await expect(page.getByRole('heading', { name: 'Gas detected is yes', level: 1 })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Breadcrumbs' })).toContainText('Gas detected is yes')
  await expect(page.getByRole('link', { name: 'Kitchen' })).toHaveAttribute('href', `/devices/${kitchen}`)
  await expect(page.getByText(`in ${roomName}`)).toBeVisible()
  await expect(page.getByRole('region', { name: 'Gas detected around this Alert' }).getByRole('img')).toHaveAccessibleName(
    /The Alert, shaded, from .+ to now\.$/,
  )

  const timeline = page.getByRole('region', { name: 'Timeline' })
  await expect(timeline).toContainText('Condition started holding')
  await expect(timeline).toContainText('Fired')
  await expect(timeline).toContainText('not yet: the condition still holds')

  const notifications = page.getByRole('region', { name: 'Notifications' })
  await expect(notifications).toContainText('Recipients were fixed when it fired.')
  const fired = notifications.getByRole('row').filter({ hasText: personName })
  await expect(fired).toContainText('Fired')
  await expect(fired).toContainText('Sent')
  await expect(timeline).toContainText('1 Notification')

  // Deleting the rule resolves the Alert, and the page follows it live.
  expect((await api.delete(`/api/alert-rules/${rule.id}`)).ok()).toBe(true)
  await expect(timeline).toContainText('rule deleted')
  await expect(page.getByText('Value when it fired')).toBeVisible()
  await expect(notifications.getByRole('row').filter({ hasText: 'Resolved' })).toContainText(personName)

  await page.goto('/alerts/00000000-0000-0000-0000-000000000000')
  await expect(page.getByRole('heading', { name: 'Alert not found', level: 1 })).toBeVisible()
})

async function created(api: APIRequestContext, path: string, data: object): Promise<{ id: string }> {
  const response = await api.post(path, { data })
  expect(response.ok(), await response.text()).toBe(true)
  return response.json()
}
