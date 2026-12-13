import { expect, test } from '@playwright/test'
import { expectLoginPage, logIn } from './admin.ts'

// These start logged out, unlike the other tests.
test.use({ storageState: { cookies: [], origins: [] } })

test('the dashboard asks for the admin login before it shows the home live', async ({ page }) => {
  await page.goto('/')
  await expectLoginPage(page)

  await logIn(page, 'not the password')
  await expect(page.getByRole('alert')).toHaveText('Wrong username or password.')
  await expectLoginPage(page)

  await logIn(page)
  await expect(page).toHaveURL(/\/$/)
  await expect(page.getByText('Live', { exact: true })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Needs your attention' })).toBeVisible()
})

test('logging out returns to the login page and keeps the home hidden', async ({ page }) => {
  await page.goto('/')
  await logIn(page)
  await expect(page.getByText('Live', { exact: true })).toBeVisible()

  await page.getByRole('button', { name: 'Log out' }).click()
  await expectLoginPage(page)

  await page.goto('/')
  await expectLoginPage(page)
  expect((await page.request.get('/api/devices')).status()).toBe(401)
})
