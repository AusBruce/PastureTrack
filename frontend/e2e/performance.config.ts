import { defineConfig } from '@playwright/test';

/**
 * Timings for NFR-001 and NFR-005, run by hand on a developer's machine (`npm run perf`), never in
 * CI: a shared runner is not the environment the targets describe. One worker, so that nothing
 * else competes with what is being timed.
 */
export default defineConfig({
  testDir: './performance',
  outputDir: '../test-results/performance',
  globalSetup: './support/global-setup.ts',
  workers: 1,
  retries: 0,
  timeout: 600_000,
  expect: { timeout: 30_000 },
  reporter: [['list']],
  use: {
    // The installed desktop Chrome, as NFR-001 asks. PERF_CHANNEL=chromium uses Playwright's.
    channel: process.env['PERF_CHANNEL'] ?? 'chrome',
    // A wrong locator fails in seconds, not at the end of the test.
    actionTimeout: 15_000,
    viewport: { width: 1280, height: 900 },
    timezoneId: 'Australia/Melbourne',
    locale: 'en-AU',
  },
});
