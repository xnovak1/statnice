import { expect, test } from '@playwright/test'
import { adminPassword, logIn, needsAdminPassword, uploadPdf } from './admin'
import { pdfWithPages } from './pdfs'

// Needs the stack started with the fake OpenRouter (`npm run fake:openrouter`, see README), which answers
// a follow-up that shares no word with the documents from the earlier questions of the conversation.

test('a follow-up is answered in context, and the conversation is kept in the browser', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  test.setTimeout(60_000)
  const marker = `quextor${Date.now()}`
  const name = `Lemmata ${marker}.pdf`
  const firstQuestion = `What does the ${marker} lemma say?`

  await logIn(page)
  await uploadPdf(
    page,
    name,
    pdfWithPages([[`The ${marker} lemma bounds every eigenvalue of a symmetric matrix.`]]),
  )
  await page.getByRole('button', { name: 'Odhlásit se' }).click()

  // 1. Ask, then follow up with a question that only makes sense in context.
  await page.getByRole('link', { name: 'Chat' }).click()
  await page.getByLabel('Vaše otázka').fill(firstQuestion)
  await page.getByRole('button', { name: 'Zeptat se' }).click()
  const answers = page.getByRole('article', { name: 'Odpověď' })
  await expect(answers.first().getByRole('button', { name: `Otevřít ${name}, s. 1` })).toBeVisible()
  await page.getByLabel('Vaše otázka').fill('And why does that hold?')
  await page.getByRole('button', { name: 'Zeptat se' }).click()
  await expect(answers).toHaveCount(2)
  await expect(answers.nth(1).getByRole('button', { name: `Otevřít ${name}, s. 1` })).toBeVisible()

  // 2. After a reload, the conversation is back, listed in the history, and its citations still open.
  await page.reload()
  await expect(answers).toHaveCount(2)
  const history = page.getByRole('navigation', { name: 'Historie konverzací' })
  await expect(history.getByRole('button', { name: firstQuestion })).toHaveAttribute(
    'aria-current',
    'true',
  )
  await answers
    .nth(1)
    .getByRole('button', { name: `Otevřít ${name}, s. 1` })
    .click()
  const viewer = page.getByRole('dialog', { name: `${name}, s. 1` })
  await expect(viewer.locator('[data-highlight]').first()).toBeVisible()
  await viewer.getByRole('button', { name: 'Zavřít' }).click()

  // 3. A new conversation starts empty; the old one can be reopened from the history.
  await page.getByRole('button', { name: 'Nová konverzace' }).click()
  await expect(answers).toHaveCount(0)
  await history.getByRole('button', { name: firstQuestion }).click()
  await expect(answers).toHaveCount(2)

  // 4. Clearing the history removes it, also after a reload.
  await page.getByRole('button', { name: 'Vymazat historii' }).click()
  await expect(history).toContainText('Zatím žádné konverzace.')
  await page.reload()
  await expect(history).toContainText('Zatím žádné konverzace.')
  await expect(answers).toHaveCount(0)
})
