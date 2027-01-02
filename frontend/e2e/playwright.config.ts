import { defineConfig, devices } from '@playwright/test';

const ci = !!process.env['CI'];

/**
 * Journeys through the built application, served by the real API, each against a freshly seeded
 * SQLite database of its own. See docs/engineering/end-to-end-testing.md.
 */
export default defineConfig({
  testDir: './journeys',
  outputDir: '../test-results',
  globalSetup: './support/global-setup.ts',
  // Nothing is shared between tests, so they may run side by side. Two keeps memory modest.
  fullyParallel: true,
  workers: 2,
  // A journey that only passes the second time is a failure to look into, not to hide.
  retries: 0,
  forbidOnly: ci,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list'], ['html', { outputFolder: '../playwright-report', open: 'never' }]],
  use: {
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    // Deliberately not the farm's, so that a time shown in the browser's own zone is caught.
    timezoneId: 'UTC',
    locale: 'en-AU',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
