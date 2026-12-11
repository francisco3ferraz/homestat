import { expect, test } from '@playwright/test'

const simulator = process.env.SIM_CONTROL_URL ?? 'http://localhost:8081'
const bedroom = '02a0c1000003'

// Runs against the shared Compose stack, so it puts the simulated Device's unit back afterwards.
test('a Device announcing a conflicting unit raises a Metric Conflict that the Admin resolves', async ({ page, request }) => {
  test.setTimeout(60_000)
  await page.goto('/')
  const card = page.getByRole('listitem', { name: "Parents' bedroom", exact: true })
  await expect(card.locator('dt:text-is("Temperature (°C)")')).toBeVisible({ timeout: 30_000 })

  try {
    expect((await request.patch(`${simulator}/devices/${bedroom}/metrics/temperature`, { data: { unit: 'C' } })).ok()).toBe(true)

    const conflicts = page.getByRole('region', { name: 'Metric Conflicts' })
    const conflict = conflicts.getByRole('listitem', { name: "Parents' bedroom: Temperature" })
    await expect(conflict).toContainText('announces Temperature in C, but the Metric is in °C')
    await expect(card.locator('dt:text-is("Temperature (C)") + dd')).toHaveText('Held')

    await conflict.getByRole('button', { name: 'Keep °C: C means the same' }).click()
    await expect(conflicts).toHaveCount(0)
    await expect(card.locator('dt:text-is("Temperature (°C)") + dd')).not.toHaveText('Held')
  } finally {
    await request.patch(`${simulator}/devices/${bedroom}/metrics/temperature`, { data: { unit: '°C' } })
  }
})
