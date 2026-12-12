import { expect, type Page } from '@playwright/test'

// The admin credential the stack under test was started with; scripts/e2e.sh sets it.
export const adminPassword =
  process.env.HOMESTAT_ADMIN_PASSWORD ??
  (() => {
    throw new Error('Set HOMESTAT_ADMIN_PASSWORD to the ADMIN_PASSWORD the stack under test was started with.')
  })()

// Where the logged-in session is saved for the tests that don't test logging in.
export const adminSession = 'e2e/.auth/admin.json'

export async function logIn(page: Page, password = adminPassword) {
  await page.getByLabel('Username').fill('admin')
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Log in' }).click()
}

export async function expectLoginPage(page: Page) {
  await expect(page.getByRole('heading', { name: 'Log in' })).toBeVisible()
  await expect(page).toHaveURL(/\/login$/)
}
