import { expect, test } from '@playwright/test'

const simulator = process.env.SIM_CONTROL_URL ?? 'http://localhost:8081'
const bedroom = '02a0c1000003'

// Runs against the shared Compose stack, so it puts the simulated Device's unit back afterwards.
test('a Device announcing a conflicting unit raises a Metric Conflict that the Admin resolves', async ({ page, request }) => {
  test.setTimeout(60_000)
  await page.goto('/devices')
  const row = page.getByRole('listitem', { name: "Parents' bedroom", exact: true })
  await expect(row).toBeVisible({ timeout: 30_000 })

  try {
    expect((await request.patch(`${simulator}/devices/${bedroom}/metrics/temperature`, { data: { unit: 'C' } })).ok()).toBe(true)
    await expect(row).toContainText('Metric Conflict')

    await page.goto('/')
    const attention = page.getByRole('region', { name: 'Needs your attention' })
    const item = attention.getByRole('link', { name: "Metric Conflict on Parents' bedroom: Temperature announced in C" })
    await item.click()
    await expect(page).toHaveURL(new RegExp(`/devices/${bedroom}$`))
    await expect(page.locator('dt:text-is("Temperature (C)") + dd')).toHaveText('Held')

    await page.goBack()
    const conflicts = page.getByRole('region', { name: 'Metric Conflicts' })
    const conflict = conflicts.getByRole('listitem', { name: "Parents' bedroom: Temperature" })
    await expect(conflict).toContainText('announces Temperature in C, but the Metric is in °C')
    await conflict.getByRole('button', { name: 'Keep °C: C means the same' }).click()
    await expect(conflicts).toHaveCount(0)
    await expect(item).toHaveCount(0)

    await page.goto(`/devices/${bedroom}`)
    await expect(page.locator('dt:text-is("Temperature (°C)") + dd')).not.toHaveText('Held')
  } finally {
    await request.patch(`${simulator}/devices/${bedroom}/metrics/temperature`, { data: { unit: '°C' } })
  }
})
