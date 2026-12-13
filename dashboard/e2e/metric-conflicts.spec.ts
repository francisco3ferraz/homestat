import { expect, test } from '@playwright/test'

const simulator = process.env.SIM_CONTROL_URL ?? 'http://localhost:8081'
const bedroom = '02a0c1000003'

// Runs against the shared Compose stack, so it puts the simulated Device's unit back afterwards.
test('a Device announcing a conflicting unit raises a Metric Conflict that the Admin resolves on its page', async ({ page, request }) => {
  test.setTimeout(60_000)
  await page.goto('/devices')
  const row = page.getByRole('listitem', { name: "Parents' bedroom", exact: true })
  await expect(row).toBeVisible({ timeout: 30_000 })

  try {
    expect((await request.patch(`${simulator}/devices/${bedroom}/metrics/temperature`, { data: { unit: 'C' } })).ok()).toBe(true)
    await expect(row).toContainText('Metric Conflict')

    await page.goto('/settings/metrics')
    const metric = page.getByRole('region', { name: 'Metrics' }).getByRole('row').filter({ hasText: 'temperature' })
    await expect(metric.getByLabel('Display name of temperature')).toHaveValue('Temperature')
    await expect(metric).toContainText('°C')
    await expect(metric).toContainText('Metric Conflict')

    await page.goto('/')
    const attention = page.getByRole('region', { name: 'Needs your attention' })
    const item = attention.getByRole('link', { name: "Metric Conflict on Parents' bedroom: Temperature announced in C" })
    await item.click()
    await expect(page).toHaveURL(new RegExp(`/devices/${bedroom}$`))

    const conflict = page.getByRole('region', { name: 'Metric Conflict: Temperature' })
    await expect(conflict).toContainText("Parents' bedroom announces Temperature in C, but the Metric is in °C")
    await expect(conflict).toContainText('Readings are held since')
    const temperature = page.getByRole('region', { name: 'Temperature history' })
    await expect(temperature).toContainText('Held until the Metric Conflict is resolved')
    await expect(temperature.getByRole('img')).toHaveCount(0)

    await conflict.getByRole('button', { name: 'Keep °C: C means the same' }).click()
    await expect(conflict).toHaveCount(0)
    await expect(temperature.getByRole('img', { name: /^Each Reading, by the Device’s clock\./ })).toBeVisible({ timeout: 30_000 })

    await page.goBack()
    await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()
    await expect(item).toHaveCount(0)
  } finally {
    await request.patch(`${simulator}/devices/${bedroom}/metrics/temperature`, { data: { unit: '°C' } })
  }
})
