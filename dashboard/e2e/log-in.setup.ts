import { expect, test as setup } from '@playwright/test'
import { adminSession, logIn } from './admin.ts'

setup('log in as the admin', async ({ page }) => {
  await page.goto('/')
  await logIn(page)
  await expect(page.getByText('Live', { exact: true })).toBeVisible()
  await page.context().storageState({ path: adminSession })
})
