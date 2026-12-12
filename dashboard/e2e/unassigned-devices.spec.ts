import { expect, test } from '@playwright/test'

test('a simulated Device appears as Unassigned on Devices, which the attention list links to', async ({ page }) => {
  await page.goto('/')

  const attention = page.getByRole('region', { name: 'Needs your attention' })
  await attention.getByRole('link', { name: /Unassigned Devices? waiting to be placed/ }).click({ timeout: 30_000 })
  await expect(page).toHaveURL(/\/devices\?filter=unassigned$/)

  const unassigned = page.getByRole('region', { name: 'Unassigned Devices' })
  await expect(unassigned).toContainText('never notify anyone until placed')
  const livingRoom = unassigned.getByRole('listitem', { name: 'Living room' })
  await expect(livingRoom).toBeVisible()
  await expect(livingRoom).toContainText('02a0c1000001')
  await expect(livingRoom).toContainText('Online')
  await expect(livingRoom).toContainText('Temperature')
  await expect(livingRoom).toContainText('Motion')

  // Every simulated Device is online, so the Offline filter, kept in the URL, leaves none.
  await page.getByRole('navigation', { name: 'Filter Devices' }).getByRole('link', { name: 'Offline' }).click()
  await expect(page).toHaveURL(/\/devices\?filter=offline$/)
  await expect(page.getByText('No Devices match this filter.')).toBeVisible()

  await page.goBack()
  await livingRoom.getByRole('link', { name: 'Living room' }).click()
  await expect(page).toHaveURL(/\/devices\/02a0c1000001$/)
})
