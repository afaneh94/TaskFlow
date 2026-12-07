import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end tests drive the real SPA against the real API and database.
 * Prerequisites (not started automatically, see README "Testing strategy"):
 *   - API on http://localhost:5101 (Development environment, seeded demo data)
 *   - SPA on http://localhost:4201 (npm start)
 * Override the SPA address with E2E_BASE_URL. Uses the locally installed Chrome by default (no browser download);
 * set E2E_BROWSER_CHANNEL= (empty) to use Playwright's bundled Chromium instead.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: process.env['CI'] ? 1 : 0,
  timeout: 60_000,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4201',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'chrome',
      use: { ...devices['Desktop Chrome'], channel: process.env['E2E_BROWSER_CHANNEL'] ?? 'chrome' },
    },
  ],
});
