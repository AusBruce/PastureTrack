import { App, expect, test } from '../support/fixtures';

const farm = (app: App) =>
  app.one<{ LowBatteryPercent: number; OfflineMinutes: number }>(
    'SELECT LowBatteryPercent, OfflineMinutes FROM Farms',
  );

// Journey 11 of PT-025.
test.describe('Alert thresholds', () => {
  test('refuses values outside the range, saves valid ones and re-evaluates every collar', async ({
    app,
    page,
  }) => {
    await page.goto('/settings');
    const battery = page.getByLabel('Low battery threshold (%)');
    const minutes = page.getByLabel('Offline after (minutes)');
    const save = page.getByRole('button', { name: 'Save changes' });
    await expect(battery).toHaveValue('20');

    await battery.fill('0');
    await minutes.fill('1441');
    await save.click();
    await expect(page.locator('mat-error')).toHaveCount(2);
    await expect(battery).toHaveAttribute('aria-invalid', 'true');
    expect(farm(app)).toEqual({ LowBatteryPercent: 20, OfflineMinutes: 15 });

    await battery.fill('45');
    await minutes.fill('30');
    await save.click();
    await expect.poll(() => farm(app)).toEqual({ LowBatteryPercent: 45, OfflineMinutes: 30 });
    await expect(page.getByRole('main')).toContainText('Thresholds saved');

    const below = app.count('Devices WHERE LastBatteryPercent < 45');
    expect(app.count("Alerts WHERE Type = 'LowBattery' AND ResolvedAt IS NULL")).toBe(below);
    await page.reload();
    await expect(battery).toHaveValue('45');
    await expect(minutes).toHaveValue('30');
    await page.goto('/dashboard');
    await expect(
      page
        .locator('app-metric-card')
        .filter({ has: page.getByRole('heading', { name: 'Low battery' }) }),
    ).toContainText(String(below));
  });

  test('tells the second of two editors, keeping their entries until they choose', async ({
    app,
    page,
    anotherPage,
  }) => {
    const other = await anotherPage();
    const battery = (on: typeof page) => on.getByLabel('Low battery threshold (%)');
    await page.goto('/settings');
    await other.goto('/settings');
    await expect(battery(page)).toHaveValue('20');
    await expect(battery(other)).toHaveValue('20');

    await battery(page).fill('45');
    await page.getByRole('button', { name: 'Save changes' }).click();
    await expect.poll(() => farm(app).LowBatteryPercent).toBe(45);

    await battery(other).fill('10');
    await other.getByRole('button', { name: /^Save/ }).click();
    await expect(
      other.getByRole('heading', { name: 'Someone else changed the thresholds' }),
    ).toBeVisible();
    await expect(battery(other)).toHaveValue('10');
    expect(farm(app).LowBatteryPercent).toBe(45);

    await other.getByRole('button', { name: 'Save my values instead' }).click();
    await expect.poll(() => farm(app).LowBatteryPercent).toBe(10);
  });
});
