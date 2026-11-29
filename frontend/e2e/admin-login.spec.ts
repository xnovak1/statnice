import { expect, test } from '@playwright/test'
import { adminPassword, adminUserName, needsAdminPassword } from './admin'

test('the admin logs in through the redirect from an admin route, then logs out', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)

  await page.goto('/admin')
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Přihlášení správce' })).toBeVisible()

  await page.getByLabel('Uživatelské jméno').fill(adminUserName)
  await page.getByLabel('Heslo').fill(adminPassword!)
  await page.getByRole('button', { name: 'Přihlásit se' }).click()

  await expect(page).toHaveURL(/\/admin$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Správa dokumentů' })).toBeVisible()

  await page.getByRole('button', { name: 'Odhlásit se' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Statnice' })).toBeVisible()
  await page.goto('/admin')
  await expect(page).toHaveURL(/\/login$/)
})
