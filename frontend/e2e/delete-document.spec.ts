import { expect, test } from '@playwright/test'
import { adminPassword, logIn, needsAdminPassword, uploadPdf } from './admin'
import { pdfWithText } from './pdfs'

// Needs the stack started with the fake OpenRouter (`npm run fake:openrouter`, see README), so the answer
// cites the passage that matches the question.

test('a deleted document is no longer cited, and an old citation to it says it was deleted', async ({
  browser,
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  test.setTimeout(60_000)
  // A word no other document has, so the fake model cites this document's passage.
  const marker = `quorvex${Date.now()}`
  const name = `Smazat ${marker}.pdf`
  const question = `What does the ${marker} lemma say?`
  const admin = await browser.newPage()
  await logIn(admin)
  await uploadPdf(admin, name, pdfWithText([`The ${marker} lemma holds for every graph.`]))

  // A visitor gets an answer that cites the document.
  await page.goto('/chat')
  await page.getByLabel('Vaše otázka').fill(question)
  await page.getByRole('button', { name: 'Zeptat se' }).click()
  const chip = page
    .getByRole('article', { name: 'Odpověď' })
    .getByRole('button', { name: `Otevřít ${name}, s. 1` })
  await expect(chip).toBeVisible()

  // The admin deletes it, after confirming.
  await admin.getByRole('button', { name: `Smazat dokument ${name}` }).click()
  const dialog = admin.getByRole('alertdialog', { name: 'Smazat dokument?' })
  await expect(dialog).toContainText(name)
  await dialog.getByRole('button', { name: 'Ano, smazat' }).click()
  await expect(
    admin.getByRole('status').filter({ hasText: `Dokument ${name} byl smazán.` }),
  ).toBeVisible()
  await expect(admin.getByRole('cell', { name, exact: true })).toHaveCount(0)

  // The old citation says the document was deleted instead of showing a broken viewer.
  await chip.click()
  const viewer = page.getByRole('dialog', { name: `${name}, s. 1` })
  await expect(viewer.getByRole('alert')).toHaveText(
    'Tento dokument byl smazán, a proto ho už nelze zobrazit.',
  )
  await expect(viewer.locator('canvas')).toHaveCount(0)
  await viewer.getByRole('button', { name: 'Zavřít' }).click()

  // The same question no longer cites it. The chat reopens the conversation (F8), so the new answer is the second.
  await page.goto('/chat')
  await page.getByLabel('Vaše otázka').fill(question)
  await page.getByRole('button', { name: 'Zeptat se' }).click()
  const answers = page.getByRole('article', { name: 'Odpověď' })
  await expect(answers).toHaveCount(2)
  await expect(answers.nth(1).getByRole('button', { name: `Otevřít ${name}, s. 1` })).toHaveCount(0)
})
