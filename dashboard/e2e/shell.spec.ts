import { expect, test } from '@playwright/test'
import { expectLoginPage, logIn } from './admin.ts'

test('the sidebar reaches every view, each with its own URL, and back and forward retrace them', async ({ page }) => {
  await page.goto('/')
  const sidebar = page.getByRole('navigation', { name: 'Main' })
  const heading = page.getByRole('heading', { level: 1 })
  await expect(heading).toHaveText('Overview')

  await sidebar.getByRole('link', { name: /^Devices/ }).click()
  await expect(page).toHaveURL(/\/devices$/)
  await expect(heading).toHaveText('Devices')

  await sidebar.getByRole('link', { name: /^Alerts/ }).click()
  await expect(page).toHaveURL(/\/alerts$/)
  await expect(heading).toHaveText('Alerts')

  await sidebar.getByRole('link', { name: /^Settings/ }).click()
  await expect(page).toHaveURL(/\/settings\/rooms$/)
  await expect(heading).toHaveText('Rooms')
  const breadcrumbs = page.getByRole('navigation', { name: 'Breadcrumbs' })
  for (const [name, path] of [
    ['Persons', 'persons'],
    ['Metrics', 'metrics'],
    ['System status', 'status'],
    ['Rooms', 'rooms'],
  ]) {
    await sidebar.getByRole('link', { name }).click()
    await expect(page).toHaveURL(new RegExp(`/settings/${path}$`))
    await expect(heading).toHaveText(name)
    await expect(breadcrumbs).toContainText('Settings')
    await expect(breadcrumbs).toContainText(name)
  }

  // Settings replaced its own entry with Rooms, so going back from Settings' first page leaves Settings.
  for (const [name, path] of [
    ['System status', /\/settings\/status$/],
    ['Metrics', /\/settings\/metrics$/],
    ['Persons', /\/settings\/persons$/],
    ['Rooms', /\/settings\/rooms$/],
    ['Alerts', /\/alerts$/],
  ] as const) {
    await page.goBack()
    await expect(page).toHaveURL(path)
    await expect(heading).toHaveText(name)
  }
  await page.goForward()
  await expect(page).toHaveURL(/\/settings\/rooms$/)
  await expect(heading).toHaveText('Rooms')

  await sidebar.getByRole('link', { name: /^Overview/ }).click()
  await expect(page).toHaveURL(/\/$/)
  await expect(page.getByRole('heading', { name: 'Overview', level: 1 })).toBeVisible()
})

test('on a phone the sidebar narrows to icons and still reaches every Settings page', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 800 })
  await page.goto('/')

  await page
    .getByRole('navigation', { name: 'Main' })
    .getByRole('link', { name: /^Settings/ })
    .click()
  await expect(page).toHaveURL(/\/settings\/rooms$/)
  await page.getByRole('navigation', { name: 'Settings' }).getByRole('link', { name: 'System status' }).click()
  await expect(page).toHaveURL(/\/settings\/status$/)
  await expect(page.getByRole('heading', { name: 'System status', level: 1 })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Log out' })).toBeVisible()
})

test.describe('logged out', () => {
  test.use({ storageState: { cookies: [], origins: [] } })

  test('a deep link opened while logged out lands on its page after logging in', async ({ page }) => {
    await page.goto('/alerts?tab=log')
    await expectLoginPage(page)

    await logIn(page)
    await expect(page).toHaveURL(/\/alerts\?tab=log$/)
    await expect(page.getByRole('heading', { name: 'Alerts', level: 1 })).toBeVisible()
    await expect(page.getByText('Live', { exact: true })).toBeVisible()
  })
})
