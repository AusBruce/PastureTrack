import { chromium, Page } from '@playwright/test';
import os from 'node:os';
import { healthyAnimal, simulate } from '../support/data';
import { App, expect, test } from '../support/fixtures';

const channel = process.env['PERF_CHANNEL'] ?? 'chrome';

function summary(times: readonly number[]) {
  const sorted = [...times].sort((a, b) => a - b);
  const at = (p: number) =>
    Math.round(sorted[Math.min(sorted.length - 1, Math.floor(sorted.length * p))] ?? 0);
  return { median: at(0.5), p95: at(0.95), max: Math.round(sorted.at(-1) ?? 0) };
}

const print = (name: string, value: unknown) => {
  console.log(`PERF ${name}: ${JSON.stringify(value)}`);
};

/** Request durations, first (cold) one reported apart from the warm ones. */
async function api(app: App, name: string, path: string, runs = 31): Promise<void> {
  const times: number[] = [];
  for (let i = 0; i < runs; i++) {
    const started = performance.now();
    await app.get(path);
    times.push(performance.now() - started);
  }
  const [cold = 0, ...warm] = times;
  print(`API ${name}`, { firstMs: Math.round(cold), ...summary(warm) });
}

/**
 * From the person's last keystroke or click to the result being on screen, timed inside the page
 * so that the driver's own delays are left out. Includes any debounce.
 */
async function interaction(
  page: Page,
  name: string,
  act: (run: number) => Promise<void>,
  shown: (run: number) => Promise<unknown>,
  runs = 11,
): Promise<void> {
  const times: number[] = [];
  for (let run = 0; run < runs; run++) {
    await page.evaluate(() => {
      const mark = () => {
        (window as unknown as { lastInput: number }).lastInput = performance.now();
      };
      for (const type of ['input', 'click', 'keydown']) {
        window.addEventListener(type, mark, { capture: true });
      }
    });
    await act(run);
    await shown(run);
    times.push(
      await page.evaluate(
        () => performance.now() - (window as unknown as { lastInput: number }).lastInput,
      ),
    );
  }
  print(`UI ${name}`, summary(times));
}

/** Waits, frame by frame, until the first row's heading is the expected text. */
const firstRowIs = (page: Page, text: string) =>
  page.waitForFunction(
    (expected) =>
      document.querySelector('main tbody tr th')?.textContent.trim() === expected &&
      !document.querySelector('main mat-progress-bar'),
    text,
    { polling: 'raf' },
  );

test('environment', ({ app, browser }) => {
  print('environment', {
    cpu: os.cpus()[0]?.model,
    cores: os.cpus().length,
    memoryGB: Math.round(os.totalmem() / 2 ** 30),
    os: `${os.type()} ${os.release()}`,
    node: process.version,
    browser: `${channel} ${browser.version()}`,
    loadAverage: os.loadavg().map((load) => Math.round(load * 10) / 10),
    animals: app.count('Livestock WHERE ArchivedAt IS NULL'),
    collars: app.count('Devices'),
    readings: app.count('Telemetry'),
  });
});

test('NFR-001: the dashboard figures after a cold-cache load', async ({ app }) => {
  const load = async () => {
    // A new browser each time, so nothing is cached.
    const browser = await chromium.launch({ channel });
    const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
    await page.goto(`${app.url}/dashboard`);
    const shown = await page.waitForFunction(
      () =>
        [...document.querySelectorAll('app-metric-card')].length === 4 &&
        [...document.querySelectorAll('app-metric-card')].every((card) =>
          /\d/.test(card.textContent),
        )
          ? performance.now()
          : false,
      undefined,
      { polling: 'raf' },
    );
    const milliseconds = Math.round((await shown.jsonValue()) as number);
    await browser.close();
    return milliseconds;
  };

  // The first load also waits for the server to compile its queries: reported, but apart.
  print('NFR-001 first load after the API started', await load());
  const loads: number[] = [];
  for (let i = 0; i < 5; i++) {
    loads.push(await load());
  }
  print('NFR-001 five cold-cache loads, ms', { loads, median: summary(loads).median });
});

test('NFR-005: search and filtering, by request', async ({ app }) => {
  const { paddock } = healthyAnimal(app);
  const at = paddock.toString();
  await api(app, 'livestock, first page', '/api/v1/livestock');
  await api(app, 'livestock search', '/api/v1/livestock?search=LV-04');
  await api(app, 'livestock by paddock', `/api/v1/livestock?paddockId=${at}`);
  await api(app, 'livestock by collar status', '/api/v1/livestock?collarStatus=Offline');
  await api(
    app,
    'livestock, combined filters, sorted, page 2 of 100',
    '/api/v1/livestock?type=Cattle&alertState=None&collarStatus=Online&sort=-name&page=2&pageSize=100',
  );
  await api(app, 'devices, first page', '/api/v1/devices');
  await api(app, 'device search', '/api/v1/devices?search=COL-14');
  await api(app, 'devices unassigned', '/api/v1/devices?assignment=Unassigned');
  await api(app, 'alerts, filtered', '/api/v1/alerts?type=Offline&status=Active');
  await api(app, 'alert history', '/api/v1/alerts?status=Resolved&pageSize=100');
  await api(app, 'dashboard', '/api/v1/dashboard');
  await api(app, 'map positions', '/api/v1/map/positions');
});

test('NFR-005: search and filtering, as a person sees it', async ({ app, page }) => {
  await page.goto('/livestock');
  await expect(page.locator('main tbody tr')).toHaveCount(25);
  const search = page.getByRole('searchbox', { name: 'Search by animal ID or name' });
  await interaction(
    page,
    'livestock search (300 ms debounce included)',
    (run) => search.fill(`LV-0${(100 + run * 7).toString()}`),
    (run) => firstRowIs(page, `LV-0${(100 + run * 7).toString()}`),
  );
  await search.fill('');
  await firstRowIs(page, 'LV-0001');

  await interaction(
    page,
    'livestock sort by identifier, both ways',
    () => page.getByRole('button', { name: /^Animal ID/ }).click(),
    (run) => firstRowIs(page, run % 2 ? 'LV-0001' : 'LV-0520'),
  );
  await page.goto('/livestock');
  await firstRowIs(page, 'LV-0001');
  await interaction(
    page,
    'livestock paging',
    (run) => page.getByRole('button', { name: run % 2 ? 'Previous page' : 'Next page' }).click(),
    (run) => firstRowIs(page, run % 2 ? 'LV-0001' : 'LV-0026'),
  );

  const [paddock] = await app.get<{ id: number; name: string }[]>('/api/v1/paddocks');
  expect(paddock).toBeDefined();
  const { id: paddockId, name: paddockName } = paddock;
  const total = async (query: string) =>
    (await app.get<{ totalCount: number }>(`/api/v1/livestock?${query}`)).totalCount;
  const shows = (count: number) =>
    page.waitForFunction(
      (text) =>
        document.querySelector('.mat-mdc-paginator-range-label')?.textContent.includes(text) &&
        !document.querySelector('main mat-progress-bar'),
      `of ${count.toString()}`,
      { polling: 'raf' },
    );
  const all = await total('');

  // Each filter applied and then cleared; both directions are timed.
  const toggle = async (
    name: string,
    label: string,
    option: string,
    clear: string,
    filtered: number,
  ) => {
    await interaction(
      page,
      name,
      async (run) => {
        await page.getByRole('combobox', { name: label }).click();
        await page.getByRole('option', { name: run % 2 ? clear : option }).click();
      },
      (run) => shows(run % 2 ? all : filtered),
    );
    // Eleven runs end with the filter on.
    await page.getByRole('combobox', { name: label }).click();
    await page.getByRole('option', { name: clear }).click();
    await shows(all);
  };
  await page.goto('/livestock');
  await shows(all);
  await toggle(
    'livestock filter by paddock',
    'Paddock',
    paddockName,
    'All paddocks',
    await total(`paddockId=${paddockId.toString()}`),
  );
  await toggle(
    'livestock filter by collar status',
    'Collar status',
    'Offline',
    'Any collar status',
    await total('collarStatus=Offline'),
  );
  await page.getByRole('combobox', { name: 'Type' }).click();
  await page.getByRole('option', { name: 'Cattle' }).click();
  await shows(await total('type=Cattle'));
  await page.getByRole('combobox', { name: 'Paddock' }).click();
  await page.getByRole('option', { name: paddockName }).click();
  const two = await total(`type=Cattle&paddockId=${paddockId.toString()}`);
  await shows(two);
  const three = await total(`type=Cattle&collarStatus=Online&paddockId=${paddockId.toString()}`);
  await interaction(
    page,
    'livestock third filter on top of two',
    async (run) => {
      await page.getByRole('combobox', { name: 'Collar status' }).click();
      await page.getByRole('option', { name: run % 2 ? 'Any collar status' : 'Online' }).click();
    },
    (run) => shows(run % 2 ? two : three),
  );

  await page.goto('/alerts');
  await expect(page.locator('main tbody tr').first()).toBeVisible();
  await interaction(
    page,
    'alert filter by status',
    async (run) => {
      await page.getByRole('combobox', { name: 'Status' }).click();
      await page.getByRole('option', { name: run % 2 ? 'All statuses' : 'Resolved' }).click();
    },
    (run) =>
      page.waitForFunction(
        (resolvedOnly) => {
          const rows = [...document.querySelectorAll('main tbody tr')];
          const open = rows.some((row) => row.textContent.includes('Still active'));
          return rows.length > 0 && (resolvedOnly ? !open : open);
        },
        run % 2 === 0,
        { polling: 'raf' },
      ),
  );
});

test('telemetry, thresholds, bulk moves and live updates', async ({ app, page }) => {
  const timed = async (work: () => Promise<unknown>) => {
    const started = performance.now();
    await work();
    return performance.now() - started;
  };

  // One full report from every collar: read, generate, ingest and judge, in batches.
  const cycles: number[] = [];
  let reporting = 0;
  for (let i = 0; i < 6; i++) {
    const before = app.count('Telemetry');
    const started = performance.now();
    await app.request('POST', '/api/v1/simulator/start', { intervalSeconds: 600 });
    await expect
      .poll(
        async () =>
          (await app.get<{ lastCycleAt: string | null }>('/api/v1/simulator')).lastCycleAt,
        {
          intervals: [20],
        },
      )
      .not.toBeNull();
    cycles.push(performance.now() - started);
    reporting = app.count('Telemetry') - before;
    await app.request('POST', '/api/v1/simulator/stop');
  }
  print(`telemetry cycle of ${reporting.toString()} readings, ms`, summary(cycles.slice(1)));

  const saves: number[] = [];
  for (let i = 0; i < 7; i++) {
    const { version } = await app.get<{ version: number }>('/api/v1/settings/thresholds');
    saves.push(
      await timed(() =>
        app.request('PUT', '/api/v1/settings/thresholds', {
          lowBatteryPercent: i % 2 ? 20 : 60,
          offlineMinutes: 15,
          version,
        }),
      ),
    );
  }
  print('save thresholds and re-evaluate every collar, ms', summary(saves.slice(1)));

  // From asking for a change to seeing it: the write, the announcement, the read and the render.
  await page.goto('/alerts');
  await expect(page.locator('app-connection-status')).toContainText('Live');
  const renders: number[] = [];
  for (let i = 0; i < 10; i++) {
    const { identifier, device } = healthyAnimal(app, i + 1);
    const button = page.getByRole('button', {
      name: `Acknowledge boundary breach for ${identifier}`,
    });
    renders.push(
      await timed(async () => {
        await simulate(app, device, 'BoundaryBreach');
        await button.waitFor();
      }),
    );
  }
  print('change requested to new alert on screen, ms', summary(renders));

  const { animal } = healthyAnimal(app, 20);
  await page.goto(`/map?animal=${animal.toString()}`);
  await expect(page.locator('app-connection-status')).toContainText('Live');
  await expect(page.locator('.pt-map-marker.is-selected')).toBeVisible();
  print('markers on the map', await page.locator('.pt-map-marker').count());

  // Every marker moving at once: how long the page is kept busy.
  await page.evaluate(() => {
    const longest = window as unknown as { tasks: number[] };
    longest.tasks = [];
    new PerformanceObserver((list) => {
      longest.tasks.push(...list.getEntries().map((entry) => entry.duration));
    }).observe({ type: 'longtask' });
  });
  await app.request('POST', '/api/v1/simulator/start', { intervalSeconds: 5 });
  await page.waitForTimeout(21_000);
  await app.request('POST', '/api/v1/simulator/stop');
  const tasks = await page.evaluate(() => (window as unknown as { tasks: number[] }).tasks);
  print('long tasks over 20 s with every collar reporting each 5 s', {
    count: tasks.length,
    longestMs: Math.round(Math.max(0, ...tasks)),
  });

  // The server goes away and comes back.
  const status = page.locator('app-connection-status');
  await app.stop();
  await expect(status).not.toContainText(/: Live/);
  print(
    'server restarted to live updates restored (includes server start-up), ms',
    Math.round(
      await timed(async () => {
        await app.start();
        await expect(status).toContainText(/: Live/, { timeout: 60_000 });
      }),
    ),
  );

  const animals = app.query<{ id: number }>(
    `SELECT p.LivestockId AS id FROM PaddockAssignments p JOIN Livestock l ON l.Id = p.LivestockId
      WHERE p.EndedAt IS NULL AND l.ArchivedAt IS NULL LIMIT 500`,
  );
  const paddocks = (await app.get<{ id: number }[]>('/api/v1/paddocks')).map((p) => p.id);
  const moves: number[] = [];
  for (let i = 0; i < 7; i++) {
    const held = new Map(
      app
        .query<{ a: number; Id: number }>(
          'SELECT LivestockId AS a, Id FROM PaddockAssignments WHERE EndedAt IS NULL',
        )
        .map((row) => [row.a, row.Id]),
    );
    moves.push(
      await timed(() =>
        app.request('POST', '/api/v1/paddock-assignments', {
          paddockId: paddocks[i % 2],
          animals: animals.map(({ id }) => ({
            livestockId: id,
            expectedAssignmentId: held.get(id) ?? null,
          })),
        }),
      ),
    );
  }
  print(`move ${animals.length.toString()} animals and judge them, ms`, summary(moves.slice(1)));
});
