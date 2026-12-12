import { expect, test } from '@playwright/test'

test('the history chart shows a simulated Device’s Readings, raw for a short range and hourly for a long one', async ({ page }) => {
  test.setTimeout(90_000)
  await page.goto('/')

  const history = page.getByRole('region', { name: 'History' })
  await history.getByRole('combobox', { name: /^Device/ }).selectOption({ label: 'Living room' })
  await history.getByRole('combobox', { name: /^Metric/ }).selectOption({ label: 'Temperature' })

  // The chart reloads with each new Reading, so the first one the simulator reports shows up.
  await history.getByRole('button', { name: '1h' }).click()
  await expect(history.getByRole('img', { name: /^Each Reading, by the Device’s clock\. \d+ Readings\.$/ })).toBeVisible({
    timeout: 60_000,
  })

  await history.getByRole('button', { name: '7d' }).click()
  await expect(history.getByRole('img', { name: /^Hourly average, with the band from minimum to maximum\./ })).toBeVisible()
})
