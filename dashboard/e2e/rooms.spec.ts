import { expect, test } from '@playwright/test'

// Runs against the shared Compose stack, so it uses its own Room and leaves the simulated Device Unassigned again.
test('a Device placed in a Room returns to Unassigned when the Room is deleted', async ({ page }) => {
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
  await expect(room.getByRole('listitem', { name: 'Living room' })).toBeVisible()
  await expect(unassigned.getByRole('listitem', { name: 'Living room' })).toHaveCount(0)

  await room.getByRole('button', { name: 'Delete Room' }).click()
  await expect(room).toHaveCount(0)
  await expect(unassigned.getByRole('listitem', { name: 'Living room' })).toBeVisible()
})
