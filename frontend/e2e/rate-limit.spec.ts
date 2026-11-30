import { expect, test } from '@playwright/test'
import { type Challenge, solveChallenge } from './captcha.ts'

// Needs the stack started with the fake OpenRouter (`npm run fake:openrouter`, see README) and the default
// limit of 20 questions per hour (QuestionRateLimit). The visitor gets an address of its own through
// X-Forwarded-For (the Vite proxy passes it on from the trusted loopback), so other specs' questions
// (which share the run's address, see playwright.config.ts) and earlier runs do not count against it.
const questionLimit = 20
const visitorAddress = `198.19.${Math.floor(Math.random() * 256)}.${1 + Math.floor(Math.random() * 254)}`

test.use({ extraHTTPHeaders: { 'X-Forwarded-For': visitorAddress } })

test('a visitor over the question limit is told when they can ask again', async ({ page }) => {
  test.setTimeout(60_000)

  // 1. Use up the limit (the answers are not needed, only the count).
  for (let i = 0; i < questionLimit; i++) {
    const challenge = (await (await page.request.get('/api/captcha/challenge')).json()) as Challenge
    const response = await page.request.post('/api/chat', {
      data: { question: `Otázka číslo ${i + 1}?`, captcha: solveChallenge(challenge) },
      headers: { Accept: 'text/event-stream' },
    })
    expect(response.status()).toBe(200)
    await response.text()
  }

  // 2. The next question in the chat is refused with a Czech message saying when to ask again.
  await page.goto('/chat')
  await page.getByLabel('Vaše otázka').fill('Co je matice?')
  await page.getByRole('button', { name: 'Zeptat se' }).click()

  await expect(page.getByRole('alert')).toHaveText(
    /^Dosáhli jste limitu otázek\. Další otázku můžete položit (\d{1,2}\. \d{1,2}\. )?v \d{1,2}:\d{2}\.$/,
  )
  // The window is an hour long, so the time shown is about an hour from now (rounded up to the minute).
  const shown = (await page.getByRole('alert').textContent())!.match(/(\d{1,2}):(\d{2})\.$/)!
  const inAnHour = new Date(Date.now() + 60 * 60_000)
  const minutesOfDay = (hours: number, minutes: number) => hours * 60 + minutes
  const difference =
    (minutesOfDay(Number(shown[1]), Number(shown[2])) -
      minutesOfDay(inAnHour.getHours(), inAnHour.getMinutes()) +
      24 * 60) %
    (24 * 60)
  expect(Math.min(difference, 24 * 60 - difference)).toBeLessThanOrEqual(2)

  // 3. The question box stays usable, so the visitor can try again later.
  await expect(page.getByLabel('Vaše otázka')).toBeEnabled()
})
