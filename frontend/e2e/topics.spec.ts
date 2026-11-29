import { expect, type Page, test } from '@playwright/test'
import { adminPassword, logIn, needsAdminPassword } from './admin'
import { pdfWithText } from './pdfs'

// Topic names are unique, so each run uses its own names and can run again against the same database.
const run = Date.now().toString(36)
const named = (name: string) => `${name} ${run}`

async function createTopic(page: Page, name: string) {
  await page.getByLabel('Název nového tématu').fill(name)
  await page.getByRole('button', { name: 'Přidat' }).click()
  await expect(page.getByRole('list', { name: 'Témata' }).getByText(name)).toBeVisible()
}

const row = (page: Page, name: string) => page.getByRole('row').filter({ hasText: name }).first()

test('the admin manages topics and assigns them to documents, and visitors filter by them', async ({
  page,
}) => {
  test.skip(!adminPassword, needsAdminPassword)
  test.setTimeout(60_000)
  const [algebra, graphs, logic] = [named('Algebra'), named('Grafy'), named('Logika')]
  const [matrices, trees] = [`Matice ${run}.pdf`, `Stromy ${run}.pdf`]

  await logIn(page)
  await page.getByRole('link', { name: 'Témata', exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Témata státnic' })).toBeVisible()
  await createTopic(page, algebra)
  await createTopic(page, named('Graphs'))
  await createTopic(page, logic)

  await page.getByRole('button', { name: `Přejmenovat ${named('Graphs')}` }).click()
  await page.getByLabel(`Nový název tématu ${named('Graphs')}`).fill(graphs)
  await page.getByRole('button', { name: 'Uložit' }).click()
  await expect(page.getByRole('list', { name: 'Témata' }).getByText(graphs)).toBeVisible()

  await page.getByLabel('Název nového tématu').fill(algebra.toUpperCase())
  await page.getByRole('button', { name: 'Přidat' }).click()
  await expect(page.getByRole('alert')).toHaveText(
    'Téma s tímto názvem už existuje. Zvolte jiný název.',
  )

  await page.getByRole('link', { name: 'Správa', exact: true }).click()
  const uploadTopics = page.getByRole('group', { name: 'Témata dokumentu', exact: true })
  for (const [name, text, topics] of [
    [matrices, 'A matrix is a rectangular array of numbers.', [algebra, logic]],
    [trees, 'A tree is a connected graph without cycles.', [graphs]],
  ] as const) {
    for (const topic of topics) {
      await uploadTopics.getByLabel(topic).check()
    }
    await page
      .getByLabel('Soubor PDF, HTML nebo Word')
      .setInputFiles({ name, mimeType: 'application/pdf', buffer: pdfWithText([name, text]) })
    await page.getByRole('button', { name: 'Nahrát' }).click()
    await expect(page.getByRole('status')).toContainText(`Dokument ${name} byl nahrán`)
  }
  await expect(row(page, matrices)).toContainText(algebra)
  await expect(row(page, matrices)).toContainText(logic)

  await page.getByRole('button', { name: `Upravit témata dokumentu ${trees}` }).click()
  await row(page, trees).getByLabel(algebra).check()
  await page.getByRole('button', { name: 'Uložit témata' }).click()
  await expect(row(page, trees).getByRole('listitem')).toHaveText([algebra, graphs])

  await page.getByRole('link', { name: 'Témata', exact: true }).click()
  await page.getByRole('button', { name: `Smazat ${logic}` }).click()
  await page.getByRole('button', { name: 'Ano, smazat' }).click()
  await expect(page.getByRole('list', { name: 'Témata' }).getByText(logic)).toHaveCount(0)

  await page.getByRole('button', { name: 'Odhlásit se' }).click()
  await page.getByRole('link', { name: 'Dokumenty' }).click()
  await expect(row(page, matrices).getByRole('listitem')).toHaveText([algebra])

  await page.getByRole('combobox', { name: 'Téma' }).selectOption({ label: graphs })
  await expect(page).toHaveURL(/\?topic=/)
  await expect(row(page, trees)).toBeVisible()
  await expect(page.getByRole('row').filter({ hasText: matrices })).toHaveCount(0)

  await page.getByRole('combobox', { name: 'Téma' }).selectOption({ label: algebra })
  await expect(row(page, matrices)).toBeVisible()
  await expect(row(page, trees)).toBeVisible()
})
