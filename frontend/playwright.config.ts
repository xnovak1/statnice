import { defineConfig, devices } from '@playwright/test'

/**
 * End-to-end tests against the running stack. Start it first with Aspire
 * (`dotnet run --project backend/src/Statnice.AppHost`), then run `npm run test:e2e`.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 2 : 0,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    trace: 'off',
    // Each run asks as a client address of its own, so reruns against the same stack stay under the
    // per-IP question limit (F9). The Vite proxy passes the header on from the trusted loopback.
    extraHTTPHeaders: {
      'X-Forwarded-For': `198.18.${Math.floor(Math.random() * 256)}.${1 + Math.floor(Math.random() * 254)}`,
    },
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        // Optional: use an already-installed Chromium instead of `npx playwright install`.
        launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_PATH || undefined },
      },
    },
  ],
})
