import { expect, test } from '@playwright/test'

const livingRoom = '02a0c1000001'

// Runs against the shared Compose stack, so it places the simulated Device in its own Room through the API and deletes
// the Room afterwards, leaving the Device Unassigned again.
test('a placed Device’s latest Readings show on its Room’s card and update without reloading', async ({ page }) => {
  test.setTimeout(150_000)
  const created = await page.request.post('/api/rooms', { data: { name: `Live room ${Date.now()}` } })
  expect(created.ok()).toBe(true)
  const room: { id: string; name: string } = await created.json()

  try {
    expect((await page.request.put(`/api/devices/${livingRoom}/room`, { data: { roomId: room.id } })).ok()).toBe(true)
    await page.goto('/')
    await expect(page.getByText('Live', { exact: true })).toBeVisible()

    const card = page.getByRole('region', { name: room.name })
    await expect(card.getByRole('link', { name: /Living room/ })).toBeVisible()
    const temperature = card.locator('dt:text-is("Temperature") + dd')
    await expect(temperature).toHaveText(/^-?\d+(\.\d+)? °C$/, { timeout: 60_000 })
    const first = await temperature.textContent()

    // The simulator reports temperature every 30 seconds, with noise, so the next Reading shows a new value.
    await expect(temperature).not.toHaveText(first!, { timeout: 90_000 })
  } finally {
    await page.request.delete(`/api/rooms/${room.id}`)
  }
})
