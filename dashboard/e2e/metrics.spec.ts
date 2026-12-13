import { expect, test } from '@playwright/test'

// Runs against the shared Compose stack, so it puts the Metric's announced name back afterwards.
test('a Metric renamed in place keeps its new name, and emptied goes back to the name its Device announced', async ({ page }) => {
  await page.goto('/settings/metrics')
  const wetness = page.getByRole('region', { name: 'Metrics' }).getByRole('row').filter({ hasText: 'wetness' })
  const name = wetness.getByLabel('Display name of wetness')
  await expect(wetness).toContainText('%')

  try {
    await name.fill('Soil moisture')
    await name.press('Enter')
    await page.reload()
    await expect(name).toHaveValue('Soil moisture')

    // Escape abandons an edit.
    await name.fill('Dampness')
    await name.press('Escape')
    await expect(name).toHaveValue('Soil moisture')

    await name.fill('')
    await name.press('Enter')
    await page.reload()
    await expect(name).toHaveValue('Wetness')
  } finally {
    await page.request.put('/api/metrics/wetness/name', { data: { name: null } })
  }
})
