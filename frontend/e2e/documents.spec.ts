import { expect, type Page, test } from '@playwright/test'
import { adminPassword, logIn, needsAdminPassword, uploadPdf } from './admin'
import { pdfWithoutText, pdfWithText } from './pdfs'

const row = (page: Page, name: string) => page.getByRole('row').filter({ hasText: name }).first()

test('the admin uploads PDFs that end ready or failed, and visitors list and download them', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  // Each upload is processed (and embedded) in the background; the helper waits until it is.
  test.setTimeout(60_000)

  await logIn(page)
  await uploadPdf(
    page,
    'Lineární algebra.pdf',
    pdfWithText(['Linear algebra', 'A matrix is a rectangular array of numbers.']),
  )
  await expect(row(page, 'Lineární algebra.pdf')).toContainText('Připraveno')

  await uploadPdf(page, 'Sken přednášky.pdf', pdfWithoutText())
  await expect(row(page, 'Sken přednášky.pdf')).toContainText('Chyba zpracování')
  await expect(row(page, 'Sken přednášky.pdf')).toContainText(
    'PDF neobsahuje text, který by šlo přečíst',
  )

  await page.getByLabel('Soubory PDF, HTML nebo Word').setInputFiles({
    name: 'poznámky.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('not a PDF'),
  })
  await page.getByRole('button', { name: 'Nahrát' }).click()
  await expect(page.getByRole('alert')).toHaveText(
    'poznámky.txt: Tento typ souboru není podporován. Nahrajte soubor PDF, HTML (.html, .htm) nebo Word (.doc, .docx).',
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

test('the admin uploads several files at once and a rejected one does not stop the rest', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  test.setTimeout(60_000)
  const run = Date.now().toString(36)
  const [first, second] = [`Hromadně A ${run}.pdf`, `Hromadně B ${run}.pdf`]

  await logIn(page)
  await page.getByLabel('Soubory PDF, HTML nebo Word').setInputFiles([
    {
      name: first,
      mimeType: 'application/pdf',
      buffer: pdfWithText(['First', 'The first of two files uploaded together.']),
    },
    { name: `poznámky ${run}.txt`, mimeType: 'text/plain', buffer: Buffer.from('not a PDF') },
    {
      name: second,
      mimeType: 'application/pdf',
      buffer: pdfWithText(['Second', 'The second of two files uploaded together.']),
    },
  ])
  await page.getByRole('button', { name: 'Nahrát' }).click()

  await expect(page.getByRole('status')).toContainText('Nahrané dokumenty (2)')
  await expect(page.getByRole('alert')).toContainText(`poznámky ${run}.txt: Tento typ souboru`)
  await expect(row(page, first)).toContainText('Připraveno', { timeout: 60_000 })
  await expect(row(page, second)).toContainText('Připraveno', { timeout: 60_000 })
  await expect(page.getByLabel('Soubory PDF, HTML nebo Word')).toHaveValue('')
})
