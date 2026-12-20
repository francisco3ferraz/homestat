import { expect, test } from '@playwright/test'
import { uploadRelease } from './firmware.ts'

test('The Admin uploads a firmware build, sees it listed newest first, and sees why a file that is not one is refused', async ({
  page,
}) => {
  // Releases are never deleted, so each run uploads a version of its own.
  const version = `e2e-${Date.now()}`
  const uploadedAfter = Date.now() - 60_000
  await page.goto('/')
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Firmware' }).click()
  await expect(page).toHaveURL(/\/firmware$/)
  await expect(page.getByRole('navigation', { name: 'Breadcrumbs' })).toHaveText('Firmware')

  await uploadRelease(page, version)

  const newest = page.getByRole('region', { name: 'Firmware Releases' }).getByRole('row').nth(1)
  await expect(newest).toContainText(version)
  await expect(newest).toContainText('Never rolled out')
  const uploadedAt = Date.parse((await newest.locator('time').getAttribute('datetime')) ?? '')
  expect(uploadedAt).toBeGreaterThan(uploadedAfter)

  await page.getByLabel('Firmware build').setInputFiles({ name: 'notes.txt', mimeType: 'text/plain', buffer: Buffer.from('Not firmware.') })
  await page.getByRole('button', { name: 'Upload' }).click()

  await expect(page.getByRole('alert')).toHaveText(
    "Couldn't upload the Firmware Release: That file isn't an ESP32 firmware build (an ESP-IDF app image, such as build/homestat.bin).",
  )
  await expect(newest).toContainText(version)
})
