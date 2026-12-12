import { expect, test } from '@playwright/test'

// Runs against the shared Compose stack, so it uses its own Room and leaves the simulated Device Unassigned again.
test('a Device placed in a Room shows its Readings on the Room’s card and returns to Unassigned when the Room is deleted', async ({
  page,
}) => {
  test.setTimeout(90_000)
  const roomName = `Test room ${Date.now()}`
  page.on('dialog', (dialog) => dialog.accept())
  const sidebar = page.getByRole('navigation', { name: 'Main' })

  await page.goto('/settings/rooms')
  await page.getByLabel('New Room').fill(roomName)
  await page.getByRole('button', { name: 'Add Room' }).click()
  await expect(page.getByRole('region', { name: roomName })).toBeVisible()

  await sidebar.getByRole('link', { name: /^Overview/ }).click()
  const room = page.getByRole('region', { name: roomName })
  await expect(room).toContainText('No Device here yet.')
  await room.getByRole('link', { name: 'Place one' }).click()
  await expect(page).toHaveURL(/\/devices\?filter=unassigned$/)

  // Placing takes effect in the list, without leaving the page.
  const unassigned = page.getByRole('region', { name: 'Unassigned Devices' })
  await unassigned.getByRole('listitem', { name: 'Living room' }).getByRole('combobox', { name: 'Room' }).selectOption({ label: roomName })
  await expect(unassigned.getByRole('listitem', { name: 'Living room' })).toHaveCount(0)
  await page.getByRole('navigation', { name: 'Filter Devices' }).getByRole('link', { name: roomName }).click()
  await expect(page.getByRole('region', { name: 'Placed Devices' }).getByRole('listitem', { name: 'Living room' })).toBeVisible()

  await sidebar.getByRole('link', { name: /^Overview/ }).click()
  await expect(room.getByRole('link', { name: /Living room/ })).toBeVisible()
  await expect(room.locator('dt:text-is("Temperature") + dd')).toHaveText(/^-?\d+(\.\d+)? °C$/, { timeout: 60_000 })
  await room.getByRole('link', { name: /Living room/ }).click()
  await expect(page).toHaveURL(/\/devices\/02a0c1000001$/)

  await page.goto('/settings/rooms')
  await page.getByRole('region', { name: roomName }).getByRole('button', { name: 'Delete Room' }).click()
  await expect(page.getByRole('region', { name: roomName })).toHaveCount(0)
  await sidebar.getByRole('link', { name: /^Devices/ }).click()
  await expect(page.getByRole('region', { name: 'Unassigned Devices' }).getByRole('listitem', { name: 'Living room' })).toBeVisible()
})
