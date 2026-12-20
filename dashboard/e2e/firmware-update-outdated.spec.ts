import { expect, test, type Page } from '@playwright/test'
import { uploadRelease } from './firmware.ts'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'
const bathroom = '02a0c1000004'

const releaseRow = (page: Page, version: string) =>
  page.getByRole('region', { name: 'Firmware Releases' }).getByRole('row').filter({ hasText: version })

/** Uploads a Release and starts its Rollout on Parents' bedroom, from the Firmware view. */
async function startRollout(page: Page, version: string) {
  await uploadRelease(page, version)
  await releaseRow(page, version).getByRole('button', { name: 'Start Rollout' }).click()
  const dialog = page.getByRole('dialog', { name: `Start a Rollout of ${version}` })
  await dialog.getByRole('combobox', { name: /^Test Device/ }).selectOption('02a0c1000003')
  await dialog.getByRole('button', { name: 'Start Rollout' }).click()
  await expect(releaseRow(page, version)).toContainText('Rollout in progress')
}

// The Living room, Kitchen, Parents' bedroom and Bathroom report a Release in the simulated home, and end this spec on
// the last one it rolls out; the Hallway reports none. Parents' bedroom is the Test Device, and Bathroom is killed to
// stand for an offline Device.
test('Once a Rollout passes, the Admin sees which Devices are Outdated and updates one, then all, and each leaves Outdated live', async ({
  page,
  request,
}) => {
  test.setTimeout(120_000)
  // Releases are never deleted, so each run uploads versions of its own.
  const version = `e2e-${Date.now()}`
  const next = `e2e-next-${Date.now()}`
  const openView = (name: string) => page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name }).click()
  const device = (name: string, on = page) => on.getByRole('listitem', { name, exact: true })
  const sign = (name: string, on = page) => device(name, on).getByText('Outdated', { exact: true })
  const update = (name: string, on = page) => device(name, on).getByRole('button', { name: 'Update' })
  const updateAll = page.getByRole('button', { name: 'Update all outdated' })

  await page.goto('/firmware')
  await startRollout(page, version)
  await expect(releaseRow(page, version)).toContainText("Passed on Parents' bedroom", { timeout: 30_000 })
  await expect(updateAll).toBeVisible()

  await openView('Devices')
  for (const name of ['Living room', 'Kitchen', 'Bathroom']) {
    await expect(sign(name)).toBeVisible()
    await expect(update(name)).toBeVisible()
  }
  for (const name of ["Parents' bedroom", 'Hallway']) {
    await expect(device(name)).toBeVisible()
    await expect(sign(name)).toHaveCount(0)
    await expect(update(name)).toHaveCount(0)
  }

  expect((await request.post(`${simulator}/devices/${bathroom}/kill`)).ok()).toBe(true)
  await expect(update('Bathroom')).toHaveCount(0)
  await expect(sign('Bathroom')).toBeVisible()
  expect((await request.post(`${simulator}/devices/${bathroom}/revive`)).ok()).toBe(true)
  await expect(update('Bathroom')).toBeVisible({ timeout: 15_000 })

  // One Device, from its own page.
  await device('Living room').getByRole('link', { name: 'Living room' }).click()
  await expect(page.getByRole('heading', { name: 'Living room', level: 1 })).toBeVisible()
  const main = page.getByRole('main')
  await expect(main.getByText('Outdated', { exact: true })).toBeVisible()
  await main.getByRole('button', { name: 'Update', exact: true }).click()
  await expect(main).toContainText(`Firmware ${version}`, { timeout: 30_000 })
  await expect(main.getByText('Outdated', { exact: true })).toHaveCount(0)
  await expect(main.getByRole('button', { name: 'Update', exact: true })).toHaveCount(0)

  // One Device, from the list. The others stay Outdated until they are updated too.
  await openView('Devices')
  await update('Kitchen').click()
  await expect(device('Kitchen')).toContainText(`Firmware ${version}`, { timeout: 30_000 })
  await expect(sign('Kitchen')).toHaveCount(0)
  await expect(sign('Bathroom')).toBeVisible()

  // While another Rollout is in progress nothing can be updated, though Bathroom is still Outdated. A second tab watches
  // the Devices, as the Rollout passes within seconds.
  const devicesTab = await page.context().newPage()
  await devicesTab.goto('/devices')
  await expect(update('Bathroom', devicesTab)).toBeVisible()
  await openView('Firmware')
  await startRollout(page, next)
  await expect(updateAll).toHaveCount(0)
  await expect(update('Bathroom', devicesTab)).toHaveCount(0)
  await expect(sign('Bathroom', devicesTab)).toBeVisible()
  await expect(releaseRow(page, next)).toContainText("Passed on Parents' bedroom", { timeout: 30_000 })
  for (const name of ['Living room', 'Kitchen', 'Bathroom']) await expect(update(name, devicesTab)).toBeVisible()

  await updateAll.click()
  for (const name of ['Living room', 'Kitchen', 'Bathroom']) {
    await expect(device(name, devicesTab)).toContainText(`Firmware ${next}`, { timeout: 30_000 })
    await expect(sign(name, devicesTab)).toHaveCount(0)
    // The specs that follow expect the simulated home online.
    await expect(device(name, devicesTab)).toContainText('Online')
  }
  await expect(updateAll).toHaveCount(0)
})
