import { expect, test, type APIRequestContext } from '@playwright/test'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'

// Runs against the shared Compose stack, so it uses its own Room and Person, and deletes them and its rules
// afterwards, leaving the simulated Kitchen online and an Unassigned Device again, even when it fails partway.
test('an anomaly injected through the simulator fires an Alert on the overview, in the Alert log and to its Room’s subscribers', async ({
  page,
  request,
}) => {
  test.setTimeout(90_000)
  const roomName = `Alert room ${Date.now()}`
  const personName = `Alert person ${Date.now()}`
  try {
    page.on('dialog', (dialog) => dialog.accept())
    await page.goto('/settings/rooms')
    await page.getByLabel('New Room').fill(roomName)
    await page.getByRole('button', { name: 'Add Room' }).click()
    await expect(page.getByRole('region', { name: roomName })).toBeVisible()

    await page.goto('/devices?filter=unassigned')
    const unassigned = page.getByRole('region', { name: 'Unassigned Devices' })
    await unassigned.getByRole('listitem', { name: 'Kitchen' }).getByRole('combobox', { name: 'Room' }).selectOption({ label: roomName })
    await expect(unassigned.getByRole('listitem', { name: 'Kitchen' })).toHaveCount(0)

    await page.goto('/')
    const room = page.getByRole('region', { name: roomName })
    const kitchen = room.getByRole('link', { name: /Kitchen/ })
    const gas = room.locator('dt:text-is("Gas detected") + dd')
    await expect(kitchen).toBeVisible()

    // The console Notifier logs each WhatsApp instead of sending it, so a made-up key still shows as sent.
    const persons = page.getByRole('region', { name: 'Persons' })
    await persons.getByRole('button', { name: 'New Person' }).click()
    const personForm = persons.getByRole('form', { name: 'New Person' })
    await personForm.getByLabel('Name').fill(personName)
    await personForm.getByLabel('WhatsApp number').fill('+34 612 345 678')
    await personForm.getByLabel('CallMeBot API key').fill('9081726')
    await personForm.getByLabel(roomName).check()
    await personForm.getByRole('button', { name: 'Add Person' }).click()
    const person = persons.getByRole('listitem', { name: personName })
    await expect(person).toContainText(`subscribed to ${roomName}`)

    const rules = page.getByRole('region', { name: 'Alert Rules' })
    async function addRule(metric: string, condition: string, threshold?: string) {
      await rules.getByRole('button', { name: 'New Alert Rule' }).click()
      const form = rules.getByRole('form', { name: 'New Alert Rule' })
      await form.getByLabel('Metric').selectOption({ label: metric })
      await form.getByLabel('Condition').selectOption({ label: condition })
      if (threshold) await form.getByLabel('Threshold').fill(threshold)
      await form.getByLabel('Chosen Rooms').check()
      await form.getByLabel(roomName).check()
      await form.getByRole('button', { name: 'Add Alert Rule' }).click()
      await expect(form).toHaveCount(0)
    }
    await addRule('Gas detected', 'is yes')
    await addRule('Temperature', 'above', '100')
    await expect(rules.getByRole('listitem', { name: 'Gas detected is yes' })).toContainText(`in ${roomName}`)

    // A rule nothing comes near is still drawn on the charts of the Devices it covers.
    await page.goto('/devices/02a0c1000002')
    const temperature = page.getByRole('region', { name: 'Temperature history' })
    await expect(temperature.getByRole('img', { name: /Alert thresholds: 100 °C\.$/ })).toBeVisible({ timeout: 60_000 })
    const covering = page.getByRole('region', { name: 'Alert Rules covering this Device' })
    await expect(covering.getByRole('listitem', { name: 'Gas detected is yes' })).toContainText(`Room Rule, in ${roomName}`)
    await expect(covering.getByRole('listitem', { name: 'Temperature above 100 °C' })).toBeVisible()
    await page.goto('/')

    const injected = await request.post(`${simulator}/devices/02a0c1000002/metrics/gas/anomaly`, {
      data: { value: true, duration: '2m' },
    })
    expect(injected.ok()).toBe(true)

    await expect(room).toContainText('Firing', { timeout: 30_000 })
    await expect(gas).toHaveText('Yes')
    const log = page.getByRole('region', { name: 'Alert log' })
    const row = log.getByRole('row').filter({ hasText: roomName })
    await expect(row).toContainText('Firing')
    await expect(row).toContainText('Gas detected is yes')
    await expect(row.getByRole('list', { name: 'Notifications' })).toContainText(`${personName}: fired, sent`)
    const notifications = page.getByRole('region', { name: 'Notification log' })
    await notifications.getByRole('combobox', { name: /^Person/ }).selectOption({ label: personName })
    const notification = notifications.getByRole('row').filter({ hasText: personName })
    await expect(notification).toContainText('Sent')
    await expect(notification).toContainText('Gas detected')

    // A Device that dies mid-Alert leaves it Firing, but shown as stale.
    expect((await request.post(`${simulator}/devices/02a0c1000002/kill`)).ok()).toBe(true)
    await expect(kitchen).toContainText('Offline', { timeout: 30_000 })
    await expect(kitchen).toContainText('last seen')
    await expect(room).toContainText('Firing · stale')
    await expect(row).toContainText('Firing (stale)')
    await kitchen.click()
    const openAlert = page.getByRole('region', { name: 'Open Alerts' }).getByRole('link', { name: /Gas detected is yes/ })
    await expect(openAlert).toContainText('Firing')
    await expect(openAlert).toContainText('stale: the Device is offline')
    await expect(openAlert).toHaveAttribute('href', /^\/alerts\/[0-9a-f-]+$/)
    const history = page.getByRole('region', { name: 'Alert history' })
    await expect(history.getByRole('row').filter({ hasText: 'Firing' })).toContainText('Gas detected is yes')
    await page.goBack()
    expect((await request.post(`${simulator}/devices/02a0c1000002/revive`)).ok()).toBe(true)
    await expect(kitchen).toContainText('Online', { timeout: 30_000 })
    await expect(row).not.toContainText('stale')
    await expect(room).not.toContainText('stale')

    await rules.getByRole('listitem', { name: 'Gas detected is yes' }).getByRole('button', { name: 'Delete' }).click()
    await expect(row).toContainText('rule deleted')
    await expect(room).not.toContainText('Firing')
    await rules.getByRole('listitem', { name: 'Temperature above 100 °C' }).getByRole('button', { name: 'Delete' }).click()
    await person.getByRole('button', { name: 'Delete' }).click()
    await expect(person).toHaveCount(0)
    await page.goto('/settings/rooms')
    await room.getByRole('button', { name: 'Delete Room' }).click()
    await expect(room).toHaveCount(0)
  } finally {
    await cleanUp(page.request, roomName, personName)
  }
})

// Puts back whatever a failed run left behind, so the next run on a kept stack starts from the home it expects. The
// test deletes these through the dashboard when it passes, so this usually finds nothing to do.
async function cleanUp(api: APIRequestContext, roomName: string, personName: string) {
  await api.post(`${simulator}/devices/02a0c1000002/revive`)
  const rooms: { id: string; name: string }[] = await (await api.get('/api/rooms')).json()
  const room = rooms.find((r) => r.name === roomName)
  if (room) {
    const rules: { id: string; roomIds: string[] }[] = await (await api.get('/api/alert-rules')).json()
    for (const rule of rules.filter((r) => r.roomIds.includes(room.id))) await api.delete(`/api/alert-rules/${rule.id}`)
  }
  const persons: { id: string; name: string }[] = await (await api.get('/api/persons')).json()
  for (const person of persons.filter((p) => p.name === personName)) await api.delete(`/api/persons/${person.id}`)
  if (room) await api.delete(`/api/rooms/${room.id}`)
}
