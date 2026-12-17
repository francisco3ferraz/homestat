import type { Page } from '@playwright/test'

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

/** Uploads a build of the given version from the Firmware view. */
export async function uploadRelease(page: Page, version: string) {
  await page
    .getByLabel('Firmware build')
    .setInputFiles({ name: 'homestat.bin', mimeType: 'application/octet-stream', buffer: appImage(version) })
  await page.getByRole('button', { name: 'Upload' }).click()
}
