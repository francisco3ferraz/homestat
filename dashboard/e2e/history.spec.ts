import { expect, test } from '@playwright/test'

const livingRoom = '02a0c1000001'

test('a Device’s page charts each of its Metrics over one range kept in the URL, raw for a short range and hourly for a long one', async ({
  page,
}) => {
  test.setTimeout(150_000)
  await page.goto(`/devices/${livingRoom}`)
  await expect(page.getByRole('heading', { name: 'Living room', level: 1 })).toBeVisible()

  const sensors = page.getByRole('region', { name: 'Sensors' })
  await expect(sensors.getByRole('listitem', { name: 'dht11' })).toContainText('Temperature (°C), Humidity (%)')
  await expect(sensors.getByRole('listitem', { name: 'pir' })).toContainText('Motion (yes/no)')

  const range = page.getByRole('navigation', { name: 'Range' })
  const temperature = page.getByRole('region', { name: 'Temperature history' })
  const humidity = page.getByRole('region', { name: 'Humidity history' })
  const motion = page.getByRole('region', { name: 'Motion history' })

  // The charts reload with each new Reading, so the first one the simulator reports shows up, Motion's within a minute.
  await range.getByRole('link', { name: '1h' }).click()
  await expect(page).toHaveURL(new RegExp(`/devices/${livingRoom}\\?range=1h$`))
  await expect(temperature.getByRole('img', { name: /^Each Reading, by the Device’s clock\. \d+ Readings\.$/ })).toBeVisible({
    timeout: 60_000,
  })
  await expect(humidity.getByRole('img', { name: /^Each Reading, by the Device’s clock\./ })).toBeVisible()
  await expect(motion.getByRole('img', { name: /^Periods of yes, by the Device’s clock\./ })).toBeVisible({ timeout: 70_000 })

  await range.getByRole('link', { name: '7d' }).click()
  await expect(temperature.getByRole('img', { name: /^Hourly min \/ avg \/ max\./ })).toBeVisible()
  await expect(temperature).toContainText('Hourly min / avg / max')

  // The range is part of the address, so a reload keeps it.
  await page.reload()
  await expect(range.getByRole('link', { name: '7d' })).toHaveAttribute('aria-current', 'true')
  await expect(temperature.getByRole('img', { name: /^Hourly min \/ avg \/ max\./ })).toBeVisible()
})

test('an unknown Device ID says the Device is not found', async ({ page }) => {
  await page.goto('/devices/0000deadbeef')
  await expect(page.getByRole('heading', { name: 'Device not found' })).toBeVisible()
})
