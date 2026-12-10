import { expect, test } from '@playwright/test'

test('a simulated Device appears as Unassigned', async ({ page }) => {
  await page.goto('/')

  const unassigned = page.getByRole('region', { name: 'Unassigned Devices' })
  const livingRoom = unassigned.getByRole('listitem', { name: 'Living room' })
  await expect(livingRoom).toBeVisible({ timeout: 30_000 })
  await expect(livingRoom).toContainText('02a0c1000001')
  await expect(livingRoom).toContainText('Temperature (°C)')
  await expect(livingRoom).toContainText('Motion (yes/no)')
})
