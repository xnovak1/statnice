import { expect, type Page } from '@playwright/test'

// The stack must run with these admin credentials (e.g. the Aspire parameters admin-username/admin-password).
export const adminUserName = process.env.E2E_ADMIN_USERNAME ?? 'admin'
export const adminPassword = process.env.E2E_ADMIN_PASSWORD

/** Why tests that need the admin are skipped when no password is set. */
export const needsAdminPassword =
  'Set E2E_ADMIN_PASSWORD to the admin password the stack was started with.'

/** Logs in from the log-in page and waits for the admin area. */
export async function logIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Uživatelské jméno').fill(adminUserName)
  await page.getByLabel('Heslo').fill(adminPassword!)
  await page.getByRole('button', { name: 'Přihlásit se' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Správa dokumentů' })).toBeVisible()
}

/** Uploads a PDF from the admin area and waits until it is processed. */
export const uploadPdf = (page: Page, name: string, buffer: Buffer) =>
  uploadFile(page, name, 'application/pdf', buffer)

/** Uploads a file from the admin area and waits until it is processed. */
export async function uploadFile(page: Page, name: string, mimeType: string, buffer: Buffer) {
  await page.getByLabel('Soubory PDF, HTML nebo Word').setInputFiles({ name, mimeType, buffer })
  await page.getByRole('button', { name: 'Nahrát' }).click()
  await waitUntilProcessed(page, name)
}

/**
 * Waits until the upload of `name` was accepted and the background worker has processed it (L3): the admin list
 * refreshes itself until its row is ready or failed.
 */
export async function waitUntilProcessed(page: Page, name: string) {
  await expect(page.getByRole('status')).toContainText(`Dokument ${name} byl nahrán`)
  const row = page.getByRole('row').filter({ hasText: name }).first()
  await expect(row).toContainText(/Připraveno|Chyba zpracování/, { timeout: 60_000 })
}
