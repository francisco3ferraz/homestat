import { expect, test } from '@playwright/test'

// The simulated home gives the Living room v0.1.0 and the Hallway no Firmware Release.
test('Devices and Device detail show the Firmware Release a Device reports, and none when it reports none', async ({ page }) => {
  await page.goto('/devices')

  const livingRoom = page.getByRole('listitem', { name: 'Living room' })
  await expect(livingRoom).toContainText('Firmware v0.1.0', { timeout: 30_000 })
  const hallway = page.getByRole('listitem', { name: 'Hallway' })
  await expect(hallway).toBeVisible()
  await expect(hallway).not.toContainText('Firmware')

  await livingRoom.getByRole('link', { name: 'Living room' }).click()
  await expect(page.getByRole('main')).toContainText('Firmware v0.1.0')

  await page.goto('/devices/02a0c1000005')
  await expect(page.getByRole('heading', { name: 'Hallway' })).toBeVisible()
  await expect(page.getByRole('main')).not.toContainText('Firmware')
})
