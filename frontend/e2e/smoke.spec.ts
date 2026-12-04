import { expect, test } from '@playwright/test'

test('the home page is the chat', async ({ page }) => {
  await page.goto('/')

  await expect(
    page.getByRole('heading', { level: 1, name: 'Zeptejte se na státnice' }),
  ).toBeVisible()
})
