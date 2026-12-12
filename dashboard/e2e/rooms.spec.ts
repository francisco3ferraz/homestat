import { expect, test } from '@playwright/test'

// Runs against the shared Compose stack, so it uses its own Room and leaves the simulated Device Unassigned again.
test('a Device placed in a Room shows its Readings there and returns to Unassigned when the Room is deleted', async ({ page }) => {
  test.setTimeout(90_000)
  const roomName = `Test room ${Date.now()}`
  page.on('dialog', (dialog) => dialog.accept())
  await page.goto('/')

  const unassigned = page.getByRole('region', { name: 'Unassigned Devices' })
  await expect(unassigned.getByRole('listitem', { name: 'Living room' })).toBeVisible({ timeout: 30_000 })

  await page.getByLabel('New Room').fill(roomName)
  await page.getByRole('button', { name: 'Add Room' }).click()
  const room = page.getByRole('region', { name: roomName })
  await expect(room).toContainText('No Devices here yet.')

  await unassigned.getByRole('listitem', { name: 'Living room' }).getByLabel('Room').selectOption({ label: roomName })
  const placed = room.getByRole('listitem', { name: 'Living room' })
  await expect(placed).toBeVisible()
  await expect(unassigned.getByRole('listitem', { name: 'Living room' })).toHaveCount(0)
  await expect(placed.locator('dt:text-is("Temperature (°C)") + dd')).toHaveText(/^-?\d+(\.\d+)?$/, { timeout: 60_000 })

  await room.getByRole('button', { name: 'Delete Room' }).click()
  await expect(room).toHaveCount(0)
  await expect(unassigned.getByRole('listitem', { name: 'Living room' })).toBeVisible()
})
