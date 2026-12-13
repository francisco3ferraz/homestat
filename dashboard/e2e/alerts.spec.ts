import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'

// Runs against the shared Compose stack, so it uses its own Room and Person, and deletes them and its rules
// afterwards, leaving the simulated Kitchen online and an Unassigned Device again, even when it fails partway.
test('an anomaly injected through the simulator fires an Alert on the Overview, on the Alerts tabs and to its Room’s subscribers', async ({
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

    // The console Notifier logs each WhatsApp instead of sending it, so a made-up key still shows as sent.
    await page.goto('/')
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

    // The New rule button belongs to the Rules tab alone, and its dialog backs out on Escape and on a click outside.
    await page.goto('/alerts')
    const tabs = page.getByRole('navigation', { name: 'Alerts tabs' })
    await expect(page.getByRole('button', { name: 'New rule' })).toHaveCount(0)
    await tabs.getByRole('link', { name: 'Rules' }).click()
    await expect(page).toHaveURL(/\/alerts\?tab=rules$/)
    await page.getByRole('button', { name: 'New rule' }).click()
    const newRule = page.getByRole('dialog', { name: 'New rule' })
    await expect(newRule).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(newRule).toHaveCount(0)
    await page.getByRole('button', { name: 'New rule' }).click()
    await page.mouse.click(5, 5)
    await expect(newRule).toHaveCount(0)

    const rules = page.getByRole('region', { name: 'Alert Rules' })
    await addRule(page, roomName, 'Gas detected', 'is yes')
    await addRule(page, roomName, 'Temperature', 'above', '100')
    const gasRule = rules.getByRole('row').filter({ hasText: 'Gas detected is yes' })
    await expect(gasRule).toContainText(`Room Rule · ${roomName}`)

    await rules.getByRole('row').filter({ hasText: 'Temperature above 100 °C' }).getByRole('button', { name: 'Edit' }).click()
    const editRule = page.getByRole('dialog', { name: 'Edit rule' })
    await expect(editRule.getByLabel('Threshold')).toHaveValue('100')
    await editRule.getByLabel('Threshold').fill('90')
    await editRule.getByRole('button', { name: 'Save' }).click()
    await expect(editRule).toHaveCount(0)
    const temperatureRule = rules.getByRole('row').filter({ hasText: 'Temperature above 90 °C' })
    await expect(temperatureRule).toBeVisible()

    // A rule nothing comes near is still drawn on the charts of the Devices it covers.
    await page.goto('/devices/02a0c1000002')
    const temperature = page.getByRole('region', { name: 'Temperature history' })
    await expect(temperature.getByRole('img', { name: /Alert thresholds: 90 °C\.$/ })).toBeVisible({ timeout: 60_000 })
    const covering = page.getByRole('region', { name: 'Alert Rules covering this Device' })
    await expect(covering.getByRole('listitem', { name: 'Gas detected is yes' })).toContainText(`Room Rule, in ${roomName}`)
    await page.goto('/')
    const room = page.getByRole('region', { name: roomName })
    const kitchen = room.getByRole('link', { name: /Kitchen/ })
    const gas = room.locator('dt:text-is("Gas detected") + dd')
    await expect(kitchen).toBeVisible()

    const injected = await request.post(`${simulator}/devices/02a0c1000002/metrics/gas/anomaly`, {
      data: { value: true, duration: '2m' },
    })
    expect(injected.ok()).toBe(true)

    await expect(room).toContainText('Firing', { timeout: 30_000 })
    await expect(gas).toHaveText('Yes')

    // Firing & Pending is the tab the Alerts view opens on.
    await page
      .getByRole('navigation', { name: 'Main' })
      .getByRole('link', { name: /Alerts/ })
      .click()
    await expect(tabs.getByRole('link', { name: /Firing & Pending/ })).toHaveAttribute('aria-current', 'page')
    const open = page.getByRole('region', { name: 'Open Alerts' })
    const card = open.getByRole('listitem').filter({ hasText: roomName })
    await expect(card).toContainText('Firing')
    await expect(card).toContainText('Kitchen')
    await expect(card).toContainText('Yes')
    await expect(card).toContainText('Notified 1 of 1 subscriber', { timeout: 15_000 })
    await expect(card.getByRole('link', { name: 'Gas detected is yes' })).toHaveAttribute('href', /^\/alerts\/[0-9a-f-]+$/)

    await tabs.getByRole('link', { name: 'Log' }).click()
    const log = page.getByRole('region', { name: 'Alert log' })
    const row = log.getByRole('row').filter({ hasText: roomName })
    await expect(row).toContainText('Firing')
    await expect(row).toContainText('Gas detected is yes')
    await row.getByRole('cell').first().click()
    await expect(page).toHaveURL(/\/alerts\/[0-9a-f-]+$/)
    await expect(page.getByRole('heading', { name: 'Gas detected is yes', level: 1 })).toBeVisible()
    await page.goBack()
    await expect(page).toHaveURL(/\/alerts\?tab=log$/)

    await tabs.getByRole('link', { name: 'Notifications' }).click()
    const notifications = page.getByRole('region', { name: 'Notification log' })
    await page.getByRole('combobox', { name: /^Person/ }).selectOption({ label: personName })
    await expect(page).toHaveURL(/[?&]person=[0-9a-f-]+/)
    const notification = notifications.getByRole('row').filter({ hasText: personName })
    await expect(notification).toContainText('Sent')
    await expect(notification.getByRole('link', { name: /Fired: Gas detected is yes/ })).toHaveAttribute('href', /^\/alerts\//)
    await page.getByRole('combobox', { name: /^Status/ }).selectOption({ label: 'Failed' })
    await expect(page).toHaveURL(/[?&]status=failed/)
    await expect(notifications).toContainText('No Notifications match.')
    await page.reload()
    await expect(page.getByRole('combobox', { name: /^Status/ })).toHaveValue('failed')

    // A Device that dies mid-Alert leaves it Firing, but shown as stale.
    expect((await request.post(`${simulator}/devices/02a0c1000002/kill`)).ok()).toBe(true)
    await page.goto('/')
    await expect(kitchen).toContainText('Offline', { timeout: 30_000 })
    await expect(kitchen).toContainText('last seen')
    await expect(room).toContainText('Firing · stale')
    await page.goto('/alerts?tab=log')
    await expect(row).toContainText('stale')
    await page.goto('/devices/02a0c1000002')
    const openAlert = page.getByRole('region', { name: 'Open Alerts' }).getByRole('link', { name: /Gas detected is yes/ })
    await expect(openAlert).toContainText('Firing')
    await expect(openAlert).toContainText('stale: the Device is offline')
    const history = page.getByRole('region', { name: 'Alert history' })
    await expect(history.getByRole('row').filter({ hasText: 'Firing' })).toContainText('Gas detected is yes')
    expect((await request.post(`${simulator}/devices/02a0c1000002/revive`)).ok()).toBe(true)
    await page.goto('/')
    await expect(kitchen).toContainText('Online', { timeout: 30_000 })
    await expect(room).not.toContainText('stale')
    await page.goto('/alerts?tab=log')
    await expect(row).not.toContainText('stale')

    // Disabling a rule slides its switch off; deleting one resolves its Alert.
    await tabs.getByRole('link', { name: 'Rules' }).click()
    await expect(gasRule).toContainText('Firing')
    const temperatureSwitch = temperatureRule.getByRole('switch')
    await expect(temperatureSwitch).toBeChecked()
    await temperatureSwitch.click()
    await expect(temperatureSwitch).not.toBeChecked()
    await gasRule.getByRole('button', { name: 'Delete' }).click()
    await expect(gasRule).toHaveCount(0)
    await tabs.getByRole('link', { name: 'Log' }).click()
    await expect(row).toContainText('rule deleted')
    await tabs.getByRole('link', { name: /Firing & Pending/ }).click()
    await expect(card).toHaveCount(0)

    await tabs.getByRole('link', { name: 'Rules' }).click()
    await temperatureRule.getByRole('button', { name: 'Delete' }).click()
    await expect(temperatureRule).toHaveCount(0)
    await page.goto('/')
    await expect(room).not.toContainText('Firing')
    await person.getByRole('button', { name: 'Delete' }).click()
    await expect(person).toHaveCount(0)
    await page.goto('/settings/rooms')
    await room.getByRole('button', { name: 'Delete Room' }).click()
    await expect(room).toHaveCount(0)
  } finally {
    await cleanUp(page.request, roomName, personName)
  }
})

async function addRule(page: Page, roomName: string, metric: string, condition: string, threshold?: string) {
  await page.getByRole('button', { name: 'New rule' }).click()
  const dialog = page.getByRole('dialog', { name: 'New rule' })
  await dialog.getByRole('combobox', { name: 'Metric' }).selectOption({ label: metric })
  await dialog.getByRole('combobox', { name: 'Condition' }).selectOption({ label: condition })
  if (threshold) await dialog.getByLabel('Threshold').fill(threshold)
  await dialog.getByLabel('Chosen Rooms').check()
  await dialog.getByLabel(roomName).check()
  await dialog.getByRole('button', { name: 'Add rule' }).click()
  await expect(dialog).toHaveCount(0)
}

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
