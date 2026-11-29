import { expect, type Page, test } from '@playwright/test'
import { pdfWithoutText, pdfWithText } from './pdfs'

// The stack must run with these admin credentials (e.g. the Aspire parameters admin-username/admin-password).
const userName = process.env.E2E_ADMIN_USERNAME ?? 'admin'
const password = process.env.E2E_ADMIN_PASSWORD

async function logIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Uživatelské jméno').fill(userName)
  await page.getByLabel('Heslo').fill(password!)
  await page.getByRole('button', { name: 'Přihlásit se' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Správa dokumentů' })).toBeVisible()
}

async function upload(page: Page, name: string, buffer: Buffer) {
  await page
    .getByLabel('Soubor PDF nebo Word')
    .setInputFiles({ name, mimeType: 'application/pdf', buffer })
  await page.getByRole('button', { name: 'Nahrát' }).click()
  await expect(page.getByRole('status')).toContainText(`Dokument ${name} byl nahrán`)
}

const row = (page: Page, name: string) => page.getByRole('row').filter({ hasText: name }).first()

test('the admin uploads PDFs that end ready or failed, and visitors list and download them', async ({
  page,
}) => {
  test.skip(!password, 'Set E2E_ADMIN_PASSWORD to the admin password the stack was started with.')
  // Each upload is processed (and embedded) before the request returns.
  test.setTimeout(60_000)

  await logIn(page)
  await upload(
    page,
    'Lineární algebra.pdf',
    pdfWithText(['Linear algebra', 'A matrix is a rectangular array of numbers.']),
  )
  await expect(row(page, 'Lineární algebra.pdf')).toContainText('Připraveno')

  await upload(page, 'Sken přednášky.pdf', pdfWithoutText())
  await expect(row(page, 'Sken přednášky.pdf')).toContainText('Chyba zpracování')
  await expect(row(page, 'Sken přednášky.pdf')).toContainText(
    'PDF neobsahuje text, který by šlo přečíst',
  )

  await page.getByLabel('Soubor PDF nebo Word').setInputFiles({
    name: 'poznámky.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('not a PDF'),
  })
  await page.getByRole('button', { name: 'Nahrát' }).click()
  await expect(page.getByRole('alert')).toHaveText(
    'Tento typ souboru není podporován. Nahrajte soubor PDF nebo Word (.doc, .docx).',
  )

  await page.getByRole('button', { name: 'Odhlásit se' }).click()
  await page.getByRole('link', { name: 'Dokumenty' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Dokumenty' })).toBeVisible()
  await expect(row(page, 'Lineární algebra.pdf')).toContainText('Připraveno')
  await expect(row(page, 'Sken přednášky.pdf')).toContainText('Chyba zpracování')

  // The link downloads the stored file under the name it was uploaded with. The header is checked
  // directly: headless Chromium names files `download` when RFC 5987 `filename*` has non-ASCII
  // characters, which desktop browsers decode.
  const link = row(page, 'Lineární algebra.pdf').getByRole('link', { name: /^Stáhnout/ })
  const response = await page.request.get((await link.getAttribute('href'))!)
  expect(response.headers()['content-type']).toBe('application/pdf')
  expect(response.headers()['content-disposition']).toContain(
    `attachment; filename="Line_rn_ algebra.pdf"; filename*=UTF-8''${encodeURIComponent('Lineární algebra.pdf')}`,
  )
  expect((await response.body()).subarray(0, 5).toString()).toBe('%PDF-')
})
