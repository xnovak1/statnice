import { expect, type Locator, type Page, test } from '@playwright/test'
import { pdfWithPages } from './pdfs'

// Needs the stack started with the fake OpenRouter (`npm run fake:openrouter`, see README), so the answer
// cites the passage that matches the question, and with these admin credentials.
const userName = process.env.E2E_ADMIN_USERNAME ?? 'admin'
const password = process.env.E2E_ADMIN_PASSWORD

async function logIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Uživatelské jméno').fill(userName)
  await page.getByLabel('Heslo').fill(password!)
  await page.getByRole('button', { name: 'Přihlásit se' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Správa dokumentů' })).toBeVisible()
}

type Box = { x: number; y: number; width: number; height: number }

const centre = (box: Box) => ({ x: box.x + box.width / 2, y: box.y + box.height / 2 })
const contains = (box: Box, point: { x: number; y: number }) =>
  point.x >= box.x &&
  point.x <= box.x + box.width &&
  point.y >= box.y &&
  point.y <= box.y + box.height

/**
 * Whether a highlight covers the rendered text: the centre of each is inside the other. PdfPig's word
 * boxes and pdf.js's text spans use different font metrics, so their edges never match exactly.
 */
async function highlightCoversText(highlights: Locator, text: Locator) {
  const textBox = await text.boundingBox()
  if (textBox === null) return false
  for (const box of await Promise.all((await highlights.all()).map((h) => h.boundingBox()))) {
    if (box !== null && contains(box, centre(textBox)) && contains(textBox, centre(box)))
      return true
  }
  return false
}

test('a citation opens the PDF at the cited page with the passage highlighted', async ({
  page,
}) => {
  test.skip(!password, 'Set E2E_ADMIN_PASSWORD to the admin password the stack was started with.')
  test.setTimeout(60_000)
  // A word no other document has, so the fake model cites this document's passage.
  const marker = `zorblax${Date.now()}`
  const name = `Vety ${marker}.pdf`
  const heading = (text: string) => ({ text, size: 22 })

  await logIn(page)
  await page.getByLabel('Soubor PDF nebo Word').setInputFiles({
    name,
    mimeType: 'application/pdf',
    buffer: pdfWithPages([
      [heading('Introduction'), 'This page is about vectors and nothing else.'],
      [heading('Theorems'), `The ${marker} theorem holds for every square matrix.`],
      [heading('Appendix'), 'Tables and further reading.'],
    ]),
  })
  await page.getByRole('button', { name: 'Nahrát' }).click()
  await expect(page.getByRole('status')).toContainText(`Dokument ${name} byl nahrán`)
  await page.getByRole('button', { name: 'Odhlásit se' }).click()

  // 1. Ask a question.
  await page.getByRole('link', { name: 'Chat' }).click()
  await page.getByLabel('Vaše otázka').fill(`What does the ${marker} theorem say?`)
  await page.getByRole('button', { name: 'Zeptat se' }).click()

  // 2. Click its citation.
  const answer = page.getByRole('article', { name: 'Odpověď' })
  await answer.getByRole('button', { name: `Otevřít ${name}, s. 2` }).click()

  // 3. The highlighted passage is visible on the right page, over the cited text.
  const viewer = page.getByRole('dialog', { name: `${name}, s. 2` })
  const citedPage = viewer.getByRole('region', { name: 'Strana 2' })
  const highlights = citedPage.locator('[data-highlight]')
  await expect(highlights).toHaveCount(2)
  await expect(highlights.first()).toBeInViewport()
  await expect(
    viewer.getByRole('region', { name: 'Strana 1' }).locator('[data-highlight]'),
  ).toHaveCount(0)
  const citedText = citedPage.locator('.textLayer span', { hasText: marker })
  await expect(citedText).toBeVisible()
  await expect.poll(() => highlightCoversText(highlights, citedText)).toBe(true)

  // The highlight stays on the text when zooming in and out.
  for (const zoom of ['Přiblížit', 'Přiblížit', 'Oddálit', 'Oddálit', 'Oddálit']) {
    const before = await highlights.first().boundingBox()
    await viewer.getByRole('button', { name: zoom }).click()
    await expect
      .poll(async () => (await highlights.first().boundingBox())?.width)
      .not.toBe(before?.width)
    await expect.poll(() => highlightCoversText(highlights, citedText)).toBe(true)
  }

  await viewer.getByRole('button', { name: 'Zavřít' }).click()
  await expect(answer).toContainText(marker)

  // The same viewer opens the document from the public list.
  await page.getByRole('link', { name: 'Dokumenty' }).click()
  await page.getByRole('link', { name, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Strana 1' }).locator('canvas')).toBeVisible()
  await expect(page.getByRole('region', { name: 'Strana 1' })).toContainText('vectors')
})
