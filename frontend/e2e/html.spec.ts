import { expect, test } from '@playwright/test'
import { adminPassword, logIn, needsAdminPassword, uploadFile } from './admin'

// Needs the stack started with the fake OpenRouter (`npm run fake:openrouter`, see README), so the answer
// cites the passage that matches the question.

test('a citation opens the HTML document scrolled to the cited section, highlighted, without running its scripts', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  test.setTimeout(60_000)
  // A word no other document has, so the fake model cites this document's passage.
  const marker = `quorblax${Date.now()}`
  const name = `Grafy ${marker}.html`
  const filler = Array.from(
    { length: 30 },
    (_, i) => `<p>Odstavec ${i + 1} o vrcholech a hranách grafu.</p>`,
  ).join('\n')
  const html = `<!DOCTYPE html>
<html lang="cs"><head><meta charset="utf-8"><title>Grafy</title>
<script>window.parent.document.body.dataset.pwned = 'head'</script></head>
<body onload="window.parent.document.body.dataset.pwned = 'onload'">
<h1>Grafy</h1>
${filler}
<h2>Stromy</h2>
<p>Strom ${marker} je souvislý graf bez cyklů.</p>
<img src="missing.png" onerror="window.parent.document.body.dataset.pwned = 'onerror'">
</body></html>`

  await logIn(page)
  await uploadFile(page, name, 'text/html', Buffer.from(html, 'utf8'))
  await page.getByRole('button', { name: 'Odhlásit se' }).click()

  await page.getByRole('link', { name: 'Chat' }).click()
  await page.getByLabel('Vaše otázka').fill(`Co je strom ${marker}?`)
  await page.getByRole('button', { name: 'Zeptat se' }).click()

  const answer = page.getByRole('article', { name: 'Odpověď' })
  await answer.getByRole('button', { name: `Otevřít ${name}, oddíl Stromy` }).click()

  const viewer = page.getByRole('dialog', { name: `${name}, oddíl Stromy` })
  const frame = viewer.frameLocator('iframe')
  const cited = frame.locator('[data-cited]')
  await expect(cited).toHaveCount(2)
  await expect(cited.first()).toHaveText('Stromy')
  await expect(cited.last()).toContainText(marker)
  await expect(cited.last()).toBeInViewport()
  await expect(frame.getByText('Odstavec 1 o vrcholech')).not.toBeInViewport()
  await expect(cited.last()).not.toHaveCSS('background-color', 'rgba(0, 0, 0, 0)')
  await expect(page.locator('body')).not.toHaveAttribute('data-pwned')

  await viewer.getByRole('button', { name: 'Zavřít' }).click()

  // The same viewer opens the document from the public list.
  await page.getByRole('link', { name: 'Dokumenty' }).click()
  await page.getByRole('link', { name, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
  await expect(page.frameLocator('iframe').getByRole('heading', { name: 'Grafy' })).toBeVisible()
  await expect(page.locator('body')).not.toHaveAttribute('data-pwned')
})
