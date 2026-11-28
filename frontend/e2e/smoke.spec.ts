import { expect, test } from '@playwright/test'

test('home page shows the database status served by the backend', async ({ page }) => {
  await page.goto('/')

  await expect(page.getByRole('heading', { level: 1, name: 'Statnice' })).toBeVisible()
  await expect(page.getByText(/^Připravena \(pgvector \d+\.\d+\.\d+\)$/)).toBeVisible()
})
