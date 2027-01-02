import { Page } from '@playwright/test';
import { healthyAnimal, returnInside, simulate } from '../support/data';
import { App, expect, test } from '../support/fixtures';
import { rows } from '../support/ui';

const status = (page: Page) => page.locator('app-connection-status');
const live = /Live updates:\s*Live\s*$/;

const totalLivestock = (page: Page) =>
  page
    .locator('app-metric-card')
    .filter({ has: page.getByRole('heading', { name: 'Total livestock' }) });

async function register(app: App, identifier: string): Promise<void> {
  const answer = await app.request('POST', '/api/v1/livestock', { identifier, type: 'Sheep' });
  expect(answer.status).toBe(201);
}

// Journey 10 of PT-025.
test.describe('Live updates', () => {
  // Timed reads are put out of reach, so that what arrives here arrived because it was announced,
  // or because reconnecting read it.
  test.use({
    environment: { Monitoring__ReconcileSeconds: '600', Monitoring__MapRefreshSeconds: '300' },
  });

  test('carries one person’s changes to another’s screens', async ({ app, page, anotherPage }) => {
    const { animal, identifier, device } = healthyAnimal(app);
    const dashboard = await anotherPage();
    const alerts = await anotherPage();
    await dashboard.goto('/dashboard');
    await alerts.goto('/alerts?type=BoundaryBreach&status=Active&pageSize=100');
    await page.goto('/livestock/new');
    for (const each of [page, dashboard, alerts]) {
      await expect(status(each)).toHaveText(live);
    }
    await expect(totalLivestock(dashboard)).toContainText('520');

    await page.getByRole('textbox', { name: 'Animal ID' }).fill('LV-9100');
    await page.getByRole('combobox', { name: 'Type' }).click();
    await page.getByRole('option', { name: 'Cattle' }).click();
    await page.getByRole('button', { name: 'Register animal' }).click();
    await expect(totalLivestock(dashboard)).toContainText('521');

    await page.goto(`/map?animal=${animal.toString()}`);
    const marker = page.locator('.pt-map-marker.is-selected');
    await expect(marker).toBeVisible();
    const before = await marker.boundingBox();
    await simulate(app, device, 'BoundaryBreach');

    await expect.poll(async () => (await marker.boundingBox())?.y).not.toBe(before?.y);
    await expect(rows(alerts).filter({ hasText: identifier })).toHaveCount(1);
  });

  test('says when it is cut off, and reads what it missed on reconnecting', async ({
    page,
    app,
  }) => {
    let blocked = false;
    const open = new Set<{ close: () => Promise<void> }>();
    await page.routeWebSocket(/\/hubs\/monitoring/, (socket) => {
      if (blocked) {
        void socket.close();
        return;
      }
      socket.connectToServer();
      open.add(socket);
    });
    await page.route('**/hubs/monitoring**', (route) =>
      blocked ? route.abort() : route.continue(),
    );
    await page.goto('/dashboard');
    await expect(status(page)).toHaveText(live);
    await expect(totalLivestock(page)).toContainText('520');

    blocked = true;
    await Promise.all([...open].map((socket) => socket.close()));
    await expect(status(page)).toContainText(/Reconnecting|Not live/);
    await register(app, 'LV-9101');
    // Nothing can reach the page, and it goes on showing what it had.
    await expect(totalLivestock(page)).toContainText('520');

    blocked = false;
    await expect(status(page)).toHaveText(live, { timeout: 45_000 });
    await expect(totalLivestock(page)).toContainText('521');

    await register(app, 'LV-9102');
    await expect(totalLivestock(page)).toContainText('522');
  });

  test('recovers by itself when the server is restarted', async ({ page, app }) => {
    await page.goto('/dashboard');
    await expect(status(page)).toHaveText(live);

    await app.stop();
    await expect(status(page)).toContainText(/Reconnecting|Not live/);
    await app.start();

    await expect(status(page)).toHaveText(live, { timeout: 45_000 });
    await register(app, 'LV-9103');
    await expect(totalLivestock(page)).toContainText('521');
  });

  test('does not let a late acknowledgement answer undo a resolution', async ({ app, page }) => {
    const herded = healthyAnimal(app);
    await simulate(app, herded.device, 'BoundaryBreach');
    await page.goto('/alerts?type=BoundaryBreach&pageSize=100');
    const row = rows(page).filter({ hasText: herded.identifier });
    await expect(row).toContainText('Open');

    let release: () => void = () => undefined;
    const held = new Promise<void>((resolve) => (release = resolve));
    let answered = false;
    await page.route('**/api/v1/alerts/*/acknowledge', async (route) => {
      // The server acts now; its answer is delivered only after the alert has been resolved.
      const response = await route.fetch();
      await held;
      await route.fulfill({ response });
      answered = true;
    });
    await page
      .getByRole('button', { name: `Acknowledge boundary breach for ${herded.identifier}` })
      .click();
    await page.getByRole('dialog').getByRole('button', { name: 'Acknowledge' }).click();

    await returnInside(app, herded);
    await expect(row).toContainText('Resolved');
    release();
    await expect.poll(() => answered).toBe(true);

    await expect(row).toContainText('Resolved');
    await expect(row).not.toContainText('Still active');
  });

  test('does not let an older set of positions move a marker back', async ({ app, page }) => {
    const { animal, device } = healthyAnimal(app);
    await page.goto(`/map?animal=${animal.toString()}`);
    await expect(status(page)).toHaveText(live);
    const marker = page.locator('.pt-map-marker.is-selected');
    await expect(marker).toBeVisible();
    const start = (await marker.boundingBox())?.y;

    let release: () => void = () => undefined;
    const held = new Promise<void>((resolve) => (release = resolve));
    let delivered = false;
    await page.route('**/api/v1/map/positions', async (route) => {
      const response = await route.fetch(); // what is true before the move
      await held;
      await route.fulfill({ response });
      delivered = true;
    });
    await page.getByRole('button', { name: 'Refresh' }).click();
    await simulate(app, device, 'BoundaryBreach');
    await expect.poll(async () => (await marker.boundingBox())?.y).not.toBe(start);
    const moved = (await marker.boundingBox())?.y;

    release();
    await expect.poll(() => delivered).toBe(true);
    await expect(page.getByRole('button', { name: 'Refresh' })).toBeEnabled();

    expect((await marker.boundingBox())?.y).toBe(moved);
  });

  test.describe('with timed reads on', () => {
    test.use({ environment: { Monitoring__ReconcileSeconds: '10' } });

    test('catches a change whose announcement was lost, while still connected', async ({
      app,
      page,
    }) => {
      await page.routeWebSocket(/\/hubs\/monitoring/, (socket) => {
        const server = socket.connectToServer();
        server.onMessage((message) => {
          // The connection stays up; only the announcements of change are lost.
          if (!message.toString().includes('Changed')) {
            socket.send(message);
          }
        });
      });
      await page.goto('/dashboard');
      await expect(status(page)).toHaveText(live);
      await expect(totalLivestock(page)).toContainText('520');

      await register(app, 'LV-9104');

      await expect(totalLivestock(page)).toContainText('521', { timeout: 25_000 });
      await expect(status(page)).toHaveText(live);
    });
  });
});
