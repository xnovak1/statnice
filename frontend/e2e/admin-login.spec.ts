import { expect, test } from '@playwright/test'

// The stack must run with these admin credentials (e.g. the Aspire parameters admin-username/admin-password).
const userName = process.env.E2E_ADMIN_USERNAME ?? 'admin'
const password = process.env.E2E_ADMIN_PASSWORD

test('the admin logs in through the redirect from an admin route, then logs out', async ({
  page,
}) => {
  test.skip(!password, 'Set E2E_ADMIN_PASSWORD to the admin password the stack was started with.')

  await page.goto('/sprava')
  await expect(page).toHaveURL(/\/prihlaseni$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Přihlášení správce' })).toBeVisible()

  await page.getByLabel('Uživatelské jméno').fill(userName)
  await page.getByLabel('Heslo').fill(password!)
  await page.getByRole('button', { name: 'Přihlásit se' }).click()

  await expect(page).toHaveURL(/\/sprava$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Správa' })).toBeVisible()

  await page.getByRole('button', { name: 'Odhlásit se' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Statnice' })).toBeVisible()
  await page.goto('/sprava')
  await expect(page).toHaveURL(/\/prihlaseni$/)
})
