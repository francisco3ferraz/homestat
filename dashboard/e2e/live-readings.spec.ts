import { expect, test } from '@playwright/test'

test('a simulated Device shows its latest Readings and they update without reloading', async ({ page }) => {
  test.setTimeout(150_000)
  await page.goto('/')
  await expect(page.getByText('Live', { exact: true })).toBeVisible()

  const temperature = page.getByRole('listitem', { name: 'Living room' }).locator('dt:text-is("Temperature (°C)") + dd')
  await expect(temperature).toHaveText(/^-?\d+(\.\d+)?$/, { timeout: 60_000 })
  const first = await temperature.textContent()

  // The simulator reports temperature every 30 seconds, with noise, so the next Reading shows a new value.
  await expect(temperature).not.toHaveText(first!, { timeout: 90_000 })
})
