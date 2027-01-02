import { expectNoSidewaysScroll, expectNoViolations } from '../support/a11y';
import { healthyAnimal } from '../support/data';
import { App } from '../support/app';
import { expect, test } from '../support/fixtures';

/** A public demonstration: Production, nothing said about writing, the simulator from configuration. */
const DEMONSTRATION = {
  ASPNETCORE_ENVIRONMENT: 'Production',
  Simulator__AutoStart: 'true',
  Simulator__IntervalSeconds: '5',
};

/** What a button or link that changes something is called in this application. */
const LINKS = /^(register|edit|assign|replace|remove|create|new paddock)\b/i;
const BUTTONS =
  /^(register|edit|archive|assign|replace|remove|create|add|retire|move|acknowledge|save|start|stop|change interval|leave paddock|low battery$|back to normal)\b/i;

// Journey 12 of PT-025, and the browser half of DA-001.
test.describe('Read-only demonstration', () => {
  test.use({ environment: DEMONSTRATION });

  test('opens without signing in, says what it is and offers nothing to change', async ({
    app,
    page,
  }) => {
    const { animal, collar, paddock } = healthyAnimal(app);
    const pages = [
      '/dashboard',
      '/livestock',
      `/livestock/${animal.toString()}`,
      `/livestock/${animal.toString()}/history`,
      `/livestock/${animal.toString()}/movements`,
      '/devices',
      `/devices/${collar.toString()}`,
      '/map',
      '/paddocks',
      `/paddocks/${paddock.toString()}`,
      '/alerts',
      '/settings',
    ];
    const banner = page.getByRole('complementary', { name: 'About this demonstration' });

    for (const path of pages) {
      await page.goto(path);
      await expect(page.locator('main h1'), path).toBeVisible();
      await expect(banner, path).toContainText('Read-only demo · All livestock and GPS data is');
      await expect(page.getByText(/^Loading/).filter({ visible: true }), path).toHaveCount(0);
      const main = page.locator('main');
      await expect(main.getByRole('link', { name: LINKS }), path).toHaveCount(0);
      await expect(main.getByRole('button', { name: BUTTONS }), path).toHaveCount(0);
    }
    await expect(page.getByRole('spinbutton', { name: 'Offline after (minutes)' })).toHaveAttribute(
      'readonly',
    );

    await page.setViewportSize({ width: 320, height: 800 });
    await expectNoSidewaysScroll(page, 'banner at 320px');
    await expectNoViolations(page, 'read-only settings at 320px');
  });

  test('explains itself when a change page is opened by its address', async ({ app, page }) => {
    const { animal, collar, paddock } = healthyAnimal(app);
    for (const path of [
      '/livestock/new',
      `/livestock/${animal.toString()}/edit`,
      `/livestock/${animal.toString()}/collar/replace`,
      `/livestock/${animal.toString()}/collar/remove`,
      '/devices/new',
      `/devices/${collar.toString()}/edit`,
      `/devices/${collar.toString()}/unassign`,
      '/paddocks/new',
      `/paddocks/${paddock.toString()}/edit`,
      '/paddocks/assign',
    ]) {
      await page.goto(path);
      await expect(page.locator('main'), path).toContainText('not available on this server');
    }
  });

  test('refuses changes sent around the interface, while monitoring carries on live', async ({
    app,
    page,
  }) => {
    const stored = () => app.count('Telemetry');
    const before = stored();
    await page.goto('/dashboard');
    // The connection negotiates by POST, one of the three requests the guard lets through.
    await expect(page.locator('app-connection-status')).toContainText(/: Live\s*$/);
    // Nobody started the simulator: configuration did.
    await expect.poll(stored, { timeout: 20_000 }).toBeGreaterThan(before);

    const { animal, collar } = healthyAnimal(app);
    const version = () =>
      app.one<{ v: number }>('SELECT Version AS v FROM Livestock WHERE Id = ?', animal).v;
    const held = version();
    const changes = [
      ['post', '/api/v1/livestock', { identifier: 'LV-9999', type: 'Cattle' }],
      ['put', `/api/v1/livestock/${animal.toString()}`, { type: 'Sheep', version: held }],
      ['post', `/api/v1/livestock/${animal.toString()}/archive`, { version: held }],
      ['put', `/api/v1/devices/${collar.toString()}`, { label: 'x', version: 0 }],
      ['delete', '/api/v1/paddocks/1?version=0', undefined],
      ['post', '/api/v1/simulator/stop', {}],
      ['put', '/api/v1/settings/thresholds', { lowBatteryPercent: 50, offlineMinutes: 15 }],
    ] as const;
    for (const [method, path, data] of changes) {
      const response = await page.request[method](path, { data });
      expect(response.status(), `${method} ${path}`).toBe(403);
      expect(((await response.json()) as { type: string }).type).toBe(
        'urn:pasturetrack:problem:read-only',
      );
    }
    expect(version()).toBe(held);
    expect(app.count("Livestock WHERE Identifier = 'LV-9999'")).toBe(0);
    expect((await app.get<{ running: boolean }>('/api/v1/simulator')).running).toBe(true);
  });
});

test('a server asked to accept changes outside Development does not start', async () => {
  await expect(
    App.create({ ASPNETCORE_ENVIRONMENT: 'Production', ReadOnly__Enabled: 'false' }),
  ).rejects.toThrow(/Writing is allowed only in Development/);
});
