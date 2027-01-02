import { test as base, expect, BrowserContext, Page } from '@playwright/test';
import { App, Environment } from './app';

export { expect };
export type { App };

// A flat grey square. Journeys never ask the real tile provider for anything.
const TILE = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mN88f/lfwAJiQPqt7dNawAAAABJRU5ErkJggg==',
  'base64',
);
const TILE_HOST = 'tile.openstreetmap.org';

interface Fixtures {
  /** Extra settings for the application under test. */
  environment: Environment;
  app: App;
  /** What went wrong in any page of this test. Empty it if a journey provokes a failure. */
  problems: string[];
  /** A second person: a browser of their own, looking at the same application. */
  anotherPage: () => Promise<Page>;
}

/** Stubs the map tiles and records whatever should not happen. */
async function watch(context: BrowserContext, appUrl: string, problems: string[]): Promise<void> {
  await context.route(
    (url) => url.hostname === TILE_HOST,
    (route) => route.fulfill({ contentType: 'image/png', body: TILE }),
  );
  context.on('request', (request) => {
    const url = new URL(request.url());
    if (url.protocol.startsWith('http') && url.hostname !== TILE_HOST) {
      if (url.origin !== appUrl) {
        problems.push(`Request to another server: ${url.origin}`);
      }
    }
  });
  context.on('response', (response) => {
    if (response.status() >= 500) {
      problems.push(`${response.status().toString()} from ${response.url()}`);
    }
  });
  context.on('weberror', (failure) => problems.push(`Page error: ${failure.error().message}`));
  context.on('console', (message) => {
    // A refused or missing request is reported by the browser; the journey judges those itself.
    if (message.type() === 'error' && !message.text().startsWith('Failed to load resource')) {
      problems.push(`Console: ${message.text()}`);
    }
  });
}

export const test = base.extend<Fixtures>({
  environment: [{}, { option: true }],

  app: async ({ environment }, provide, testInfo) => {
    const app = await App.create(environment);
    await provide(app);
    if (testInfo.status !== testInfo.expectedStatus) {
      await testInfo.attach('application.log', { body: app.log, contentType: 'text/plain' });
    }
    await app.stop();
    try {
      // Every journey also leaves the database it used sound.
      expect(app.integrityProblems(), 'problems in the database').toEqual([]);
    } finally {
      await app.dispose();
    }
  },

  baseURL: async ({ app }, provide) => {
    await provide(app.url);
  },

  // eslint-disable-next-line no-empty-pattern -- Playwright requires the destructuring form
  problems: async ({}, provide) => {
    await provide([]);
  },

  context: async ({ context, app, problems }, provide) => {
    await watch(context, app.url, problems);
    await provide(context);
    expect(problems, 'problems seen in the browser').toEqual([]);
  },

  anotherPage: async ({ browser, app, problems }, provide) => {
    const contexts: BrowserContext[] = [];
    await provide(async () => {
      const context = await browser.newContext({ baseURL: app.url, timezoneId: 'UTC' });
      contexts.push(context);
      await watch(context, app.url, problems);
      return context.newPage();
    });
    await Promise.all(contexts.map((context) => context.close()));
  },
});
