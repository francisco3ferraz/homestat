import { expect, test } from '@playwright/test'

// An ESP32 app image as ESP-IDF lays it out: the 24-byte image header (magic 0xE9, chip ID 0 for the ESP32 at offset
// 12), the first segment's 8-byte header, then the 256-byte app descriptor (magic 0xABCD5432) with its version at
// offset 16.
function appImage(version: string) {
  const image = Buffer.alloc(24 + 8 + 256)
  image[0] = 0xe9
  image[1] = 1
  image.writeUInt32LE(256, 28)
  image.writeUInt32LE(0xabcd5432, 32)
  image.write(version, 48, 'ascii')
  return image
}

test('The Admin uploads a firmware build, sees it listed newest first, and sees why a file that is not one is refused', async ({
  page,
}) => {
  // Releases are never deleted, so each run uploads a version of its own.
  const version = `e2e-${Date.now()}`
  const uploadedAfter = Date.now() - 60_000
  await page.goto('/')
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Firmware' }).click()
  await expect(page).toHaveURL(/\/firmware$/)

  await page
    .getByLabel('Firmware build')
    .setInputFiles({ name: 'homestat.bin', mimeType: 'application/octet-stream', buffer: appImage(version) })
  await page.getByRole('button', { name: 'Upload' }).click()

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
