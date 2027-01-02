import { expect, test } from '../support/fixtures';

// Journey 1 of PT-025.
test.describe('Dashboard', () => {
  test('shows the farm figures the API reports, and says the data is simulated', async ({
    app,
    page,
  }) => {
    const figures = await app.get<{
      totalLivestock: number;
      deviceHealth: { online: number; offline: number; lowBattery: number };
      alertsByType: { boundaryBreach: number; lowBattery: number; offline: number };
    }>('/api/v1/dashboard');

    await page.goto('/');

    await expect(page).toHaveURL(/\/dashboard$/);
    await expect(page.getByRole('heading', { level: 1, name: 'Farm overview' })).toBeVisible();
    const summary = page.getByRole('group', { name: 'Summary figures' });
    for (const [label, value] of [
      ['Total livestock', figures.totalLivestock],
      ['Online collars', figures.deviceHealth.online],
      ['Offline collars', figures.deviceHealth.offline],
      ['Low battery', figures.deviceHealth.lowBattery],
    ] as const) {
      const card = summary
        .locator('app-metric-card')
        .filter({ has: page.getByRole('heading', { name: label }) });
      await expect(card).toContainText(String(value));
    }
    const alerts = page.locator('app-alert-summary');
    const total = Object.values(figures.alertsByType).reduce((sum, count) => sum + count, 0);
    await expect(alerts).toContainText(String(total));
    await expect(alerts).toContainText(`Boundary breach`);
    await expect(page.getByText('Simulated data', { exact: false }).first()).toBeVisible();
    expect(figures.totalLivestock).toBe(app.count('Livestock WHERE ArchivedAt IS NULL'));
  });

  test.describe('when the server cannot be reached', () => {
    // The timed read would recover the page by itself, before Retry could be pressed.
    test.use({ environment: { Monitoring__ReconcileSeconds: '600' } });

    test('says it is loading, then that it failed, and recovers when asked again', async ({
      page,
    }) => {
      let failing = true;
      let release: () => void = () => undefined;
      const held = new Promise<void>((resolve) => (release = resolve));
      await page.route('**/api/v1/dashboard', async (route) => {
        await held;
        return failing ? route.abort() : route.continue();
      });

      await page.goto('/dashboard');
      await expect(page.getByRole('status').filter({ hasText: /loading/i })).toHaveCount(1);

      release();
      await expect(page.getByRole('alert')).toContainText('could not be loaded');

      failing = false;
      await page.getByRole('button', { name: 'Retry' }).click();
      await expect(page.getByRole('alert')).toHaveCount(0);
      await expect(page.getByRole('group', { name: 'Summary figures' })).toContainText('520');
    });
  });
});
