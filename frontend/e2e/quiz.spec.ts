import { expect, test } from '@playwright/test'
import { adminPassword, logIn, needsAdminPassword, uploadPdf } from './admin'
import { pdfWithPages } from './pdfs'

// Needs the stack started with the fake OpenRouter (`npm run fake:openrouter`, see README), which answers the
// quiz's prompts: a fixed question, and a partly correct evaluation citing passage [1]. As a visitor, the page
// solves a real CAPTCHA challenge (L2, low difficulty in Aspire) for each request.

/** Whether a quiz request carried a CAPTCHA solution (base64 JSON with the solved number). */
const solvedNumber = (captcha: unknown) =>
  typeof captcha === 'string' ? (JSON.parse(atob(captcha)) as { number: unknown }).number : null

test('a quiz question is answered, evaluated, and its citation opens the passage highlighted', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  test.setTimeout(60_000)
  // At least one ready document; the quiz picks one at random, so any document of the stack may be cited.
  await logIn(page)
  await uploadPdf(
    page,
    `Kviz ${Date.now()}.pdf`,
    pdfWithPages([[{ text: 'Matrices', size: 22 }, 'A matrix is a rectangular array of numbers.']]),
  )
  await page.getByRole('button', { name: 'Odhlásit se' }).click()

  await page.getByRole('link', { name: 'Kvíz' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Kvíz' })).toBeVisible()
  const questionResponse = page.waitForResponse('**/api/quiz/questions')
  await page.getByRole('button', { name: 'Začít kvíz' }).click()
  const questionRequest = (await questionResponse).request()
  expect((await questionResponse).status()).toBe(200)
  expect(solvedNumber(questionRequest.postDataJSON().captcha)).toEqual(expect.any(Number))

  await expect(
    page.getByRole('heading', { name: 'Co říkají studijní materiály o tomto tématu?' }),
  ).toBeVisible()
  await expect(page.getByRole('button', { name: 'Odeslat odpověď' })).toBeDisabled()
  await page.getByLabel('Vaše odpověď').fill('Je to tabulka čísel.')
  const evaluationResponse = page.waitForResponse('**/api/quiz/evaluations')
  await page.getByRole('button', { name: 'Odeslat odpověď' }).click()
  expect((await evaluationResponse).status()).toBe(200)
  expect(solvedNumber((await evaluationResponse).request().postDataJSON().captcha)).toEqual(
    expect.any(Number),
  )

  const evaluation = page.getByRole('article', { name: 'Hodnocení' })
  await expect(evaluation.getByText('Částečně správně')).toBeVisible()
  await expect(page.getByText('Správně: 0 / 1')).toBeVisible()

  await evaluation.getByRole('button', { name: /^Otevřít / }).click()
  const viewer = page.getByRole('dialog')
  await expect(viewer).toBeVisible()
  // A PDF passage is drawn over the page; an HTML passage is marked inside the sandboxed frame.
  // Playwright does not allow a frame locator inside `or`, so wait for either viewer first.
  await expect(
    viewer.getByTestId('citation-highlight').or(viewer.locator('iframe')).first(),
  ).toBeVisible()
  const highlight =
    (await viewer.locator('iframe').count()) > 0
      ? viewer.frameLocator('iframe').locator('[data-cited]')
      : viewer.getByTestId('citation-highlight')
  await expect(highlight.first()).toBeVisible()

  await viewer.getByRole('button', { name: 'Zavřít' }).click()
  await page.getByRole('button', { name: 'Další otázka' }).click()
  await expect(page.getByLabel('Vaše odpověď')).toHaveValue('')
})
