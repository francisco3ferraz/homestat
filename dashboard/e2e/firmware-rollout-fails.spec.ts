import { expect, test } from '@playwright/test'
import { uploadRelease } from './firmware.ts'

const simulator = process.env.SIMULATOR_URL ?? 'http://localhost:8081'
const bedroom = '02a0c1000003'

// Parents' bedroom reports a Release in the simulated home; the simulator's control API makes its next update roll
// back, so it reconnects announcing the version it had. firmware-rollout.spec.ts later moves it to a new Release.
test('A Rollout whose Test Device goes back to its old version fails live, with its reason, and the Release offers no Rollout', async ({
  page,
  request,
}) => {
  // Releases are never deleted, so each run uploads a version of its own.
  const version = `e2e-bad-${Date.now()}`
  const other = `e2e-other-${Date.now()}`
  await page.goto('/firmware')
  const rows = page.getByRole('region', { name: 'Firmware Releases' }).getByRole('row')
  await uploadRelease(page, other)
  await expect(rows.filter({ hasText: other })).toContainText('Never rolled out')
  await uploadRelease(page, version)
  const release = rows.filter({ hasText: version })
  await expect(release).toContainText('Never rolled out')

  expect((await request.post(`${simulator}/devices/${bedroom}/roll-back-next-update`)).ok()).toBe(true)
  await release.getByRole('button', { name: 'Start Rollout' }).click()
  const dialog = page.getByRole('dialog', { name: `Start a Rollout of ${version}` })
  const picker = dialog.getByRole('combobox', { name: /^Test Device/ })
  // The option reads "Parents' bedroom (<the version it runs>)".
  const running = (await picker.getByRole('option', { name: /^Parents' bedroom/ }).textContent())!.match(/\((.+)\)$/)![1]
  await picker.selectOption(bedroom)
  await dialog.getByRole('button', { name: 'Start Rollout' }).click()
  await expect(dialog).toBeHidden()

  await expect(release).toContainText('Failed', { timeout: 30_000 })
  await expect(release).toContainText(`Parents' bedroom went back to ${running}`)
  // Another Release can be rolled out again, so only the failed one has lost its button.
  await expect(rows.filter({ hasText: other }).getByRole('button', { name: 'Start Rollout' })).toBeVisible()
  await expect(release.getByRole('button', { name: 'Start Rollout' })).toHaveCount(0)
})
