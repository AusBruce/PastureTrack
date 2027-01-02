import { healthyAnimal } from '../support/data';
import { App, expect, test } from '../support/fixtures';

const battery = (app: App, collar: number) =>
  app.one<{ LastBatteryPercent: number }>(
    'SELECT LastBatteryPercent FROM Devices WHERE Id = ?',
    collar,
  ).LastBatteryPercent;

const readings = (app: App, collar: number) => app.count('Telemetry WHERE DeviceId = ?', collar);

// Journey 8 of PT-025.
test.describe('GPS simulator', () => {
  test('starts, changes its interval and stops', async ({ app, page }) => {
    const stored = app.count('Telemetry');
    await page.goto('/map');
    const panel = page.getByRole('region', { name: 'Telemetry simulator' });
    await expect(panel).toContainText('Stopped');

    const interval = panel.getByLabel('Seconds between reports');
    await interval.fill('5');
    await panel.getByRole('button', { name: 'Start' }).click();
    await expect(panel).toContainText(/Running\s*: every 5 seconds/);
    await expect.poll(() => app.count('Telemetry'), { timeout: 20_000 }).toBeGreaterThan(stored);

    await interval.fill('60');
    await panel.getByRole('button', { name: 'Change interval' }).click();
    await expect(panel).toContainText(/Running\s*: every 60 seconds/);

    await panel.getByRole('button', { name: 'Stop', exact: true }).click();
    await expect(panel).toContainText('Stopped');
    const afterStop = app.count('Telemetry');
    expect((await app.get<{ running: boolean }>('/api/v1/simulator')).running).toBe(false);
    expect(app.count('Telemetry')).toBe(afterStop);
  });

  test('plays each scenario, and recovers a drained battery after others', async ({
    app,
    page,
  }) => {
    const { animal, collar, device } = healthyAnimal(app);
    await page.goto(`/map?animal=${animal.toString()}`);
    const scenarios = page.getByRole('group', { name: `Scenarios for ${device}` });
    const press = (name: string) => scenarios.getByRole('button', { name }).click();
    const abnormal = page.getByRole('list', { name: 'Collars not behaving normally' });

    await press('Low battery');
    await expect.poll(() => battery(app, collar)).toBeLessThan(20);
    await expect(abnormal).toContainText(device);

    await press('Leave paddock');
    await expect
      .poll(() => app.count("Alerts WHERE LivestockId = ? AND Type = 'BoundaryBreach'", animal))
      .toBe(1);

    await press('Stop reporting');
    await expect(abnormal).toContainText(device);
    const silent = readings(app, collar);

    // Back to normal after the two other scenarios still recharges the drained collar.
    await press('Back to normal');
    await expect.poll(() => battery(app, collar)).toBeGreaterThan(90);
    expect(readings(app, collar)).toBeGreaterThan(silent);
    await expect(abnormal).toHaveCount(0);
  });
});
