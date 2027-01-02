import { healthyAnimal, openBreaches, returnInside, simulate } from '../support/data';
import { App, expect, test } from '../support/fixtures';
import { rows } from '../support/ui';

interface AlertRow {
  readonly Id: number;
  readonly AcknowledgedAt: string | null;
  readonly ResolvedAt: string | null;
}

const alertsFor = (app: App, column: 'LivestockId' | 'DeviceId', id: number, type: string) =>
  app.query<AlertRow>(
    `SELECT Id, AcknowledgedAt, ResolvedAt FROM Alerts WHERE ${column} = ? AND Type = ? ORDER BY Id`,
    id,
    type,
  );

// Journey 9 of PT-025.
test.describe('Alert lifecycle', () => {
  test('raises one breach, keeps it through acknowledgement, resolves it and starts anew (BR-008, BR-010, BR-014)', async ({
    app,
    page,
  }) => {
    const herded = healthyAnimal(app);
    const { animal, identifier, device } = herded;
    const row = rows(page).filter({ hasText: identifier });
    await page.goto('/alerts?type=BoundaryBreach&status=Active&pageSize=100');
    await expect(rows(page).first()).toBeVisible();

    await simulate(app, device, 'BoundaryBreach');
    await simulate(app, device, 'BoundaryBreach');
    await expect(row).toHaveCount(1);
    expect(alertsFor(app, 'LivestockId', animal, 'BoundaryBreach')).toHaveLength(1);

    await page
      .getByRole('button', { name: `Acknowledge boundary breach for ${identifier}` })
      .click();
    await page.getByRole('dialog').getByRole('button', { name: 'Acknowledge' }).click();
    await expect(row).toContainText('Acknowledged');
    await expect(row).toContainText('Still active'); // BR-014
    const [acknowledged] = alertsFor(app, 'LivestockId', animal, 'BoundaryBreach');
    expect(acknowledged.AcknowledgedAt).not.toBeNull();
    expect(acknowledged.ResolvedAt).toBeNull();

    await returnInside(app, herded);
    await expect(row).toHaveCount(0);
    const [resolved] = alertsFor(app, 'LivestockId', animal, 'BoundaryBreach');
    expect(resolved.ResolvedAt).not.toBeNull();
    expect(resolved.AcknowledgedAt).toBe(acknowledged.AcknowledgedAt);

    await simulate(app, device, 'BoundaryBreach');
    await expect(row).toHaveCount(1);
    expect(alertsFor(app, 'LivestockId', animal, 'BoundaryBreach')).toHaveLength(2);
    expect(openBreaches(app, animal)).toBe(1);
  });

  test('raises and resolves a low battery alert (BR-006)', async ({ app, page }) => {
    const { collar, device } = healthyAnimal(app);
    await page.goto('/alerts?type=LowBattery&status=Active&pageSize=100');
    const row = rows(page).filter({ hasText: device });
    await expect(rows(page).first()).toBeVisible();

    await simulate(app, device, 'LowBattery');
    await expect(row).toHaveCount(1);
    await simulate(app, device, 'LowBattery');
    expect(alertsFor(app, 'DeviceId', collar, 'LowBattery')).toHaveLength(1);

    await simulate(app, device, 'Normal');
    await expect(row).toHaveCount(0);
    expect(alertsFor(app, 'DeviceId', collar, 'LowBattery')[0].ResolvedAt).not.toBeNull();
  });

  test('finds a silent collar, marks its location stale, and recovers (BR-007, BR-013)', async ({
    app,
    page,
  }) => {
    const { animal, collar, device } = healthyAnimal(app);
    await page.goto('/alerts?type=Offline&status=Active&pageSize=100');
    const row = rows(page).filter({ hasText: device });
    await expect(rows(page).first()).toBeVisible();
    await expect(row).toHaveCount(0);

    // Time is not waited for: the collar's last report is put an hour into the past, and the
    // application's own timed check has to notice.
    app.prepare(
      "UPDATE Devices SET LastReceivedAt = datetime('now', '-60 minutes') WHERE Id = ?",
      collar,
    );
    await expect(row).toHaveCount(1, { timeout: 20_000 });
    const stale = () =>
      app.one<{ LocationStale: number }>('SELECT LocationStale FROM Livestock WHERE Id = ?', animal)
        .LocationStale;
    expect(stale()).toBe(1);
    await page.goto(`/map?animal=${animal.toString()}`);
    await expect(page.locator('main')).toContainText('Stale location.');

    await simulate(app, device, 'Normal');
    await expect(page.locator('main')).toContainText('Current location.');
    expect(stale()).toBe(0);
    expect(alertsFor(app, 'DeviceId', collar, 'Offline')[0].ResolvedAt).not.toBeNull();
  });
});
