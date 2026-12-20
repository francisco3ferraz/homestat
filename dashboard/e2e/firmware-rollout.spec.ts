import { expect, test } from '@playwright/test'
import { uploadRelease } from './firmware.ts'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'

// Parents' bedroom reports a Release in the simulated home, and no other spec minds which one. Bathroom reports one
// too, and is killed to stand for an offline Device; the Hallway reports none. The e2e stack passes a Rollout 5 s after
// its Test Device is back on the Release.
test('The Admin starts a Rollout on an online Test Device that reports a Release and watches it pass, live', async ({ page, request }) => {
  // Releases are never deleted, so each run uploads a version of its own.
  const version = `e2e-${Date.now()}`
  await page.goto('/firmware')
  await uploadRelease(page, version)
  const release = page.getByRole('region', { name: 'Firmware Releases' }).getByRole('row').filter({ hasText: version })
  await expect(release).toContainText('Never rolled out')

  expect((await request.post(`${simulator}/devices/02a0c1000004/kill`)).ok()).toBe(true)
  await release.getByRole('button', { name: 'Start Rollout' }).click()
  const dialog = page.getByRole('dialog', { name: `Start a Rollout of ${version}` })
  const picker = dialog.getByRole('combobox', { name: /^Test Device/ })
  await expect(picker.getByRole('option', { name: /^Bathroom/ })).toHaveCount(0)
  await expect(picker.getByRole('option', { name: /^Hallway/ })).toHaveCount(0)
  await expect(picker.getByRole('option', { name: /^Parents' bedroom/ })).toHaveCount(1)
  expect((await request.post(`${simulator}/devices/02a0c1000004/revive`)).ok()).toBe(true)
  await expect(picker.getByRole('option', { name: /^Bathroom/ })).toHaveCount(1, { timeout: 15_000 })

  await picker.selectOption('02a0c1000003')
  await dialog.getByRole('button', { name: 'Start Rollout' }).click()

  await expect(dialog).toBeHidden()
  await expect(release).toContainText('Rollout in progress')
  await expect(page.getByRole('button', { name: 'Start Rollout' })).toHaveCount(0)
  await expect(release).toContainText(`Parents' bedroom has run ${version} since`, { timeout: 30_000 })
  await expect(release).toContainText("Passed on Parents' bedroom", { timeout: 30_000 })
  await expect(release).toContainText('Current')
  await expect(release.getByRole('button', { name: 'Start Rollout' })).toHaveCount(0)
})
