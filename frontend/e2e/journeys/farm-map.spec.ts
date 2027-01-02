import { healthyAnimal } from '../support/data';
import { expect, test } from '../support/fixtures';

interface Positions {
  readonly items: readonly { readonly id: number; readonly isStale: boolean }[];
  readonly activeAnimals: number;
  readonly withoutLocation: number;
}

// Journey 5 of PT-025. The background tiles are stubbed; everything else is real.
test.describe('Farm map and movement history', () => {
  // Seeded readings are up to five minutes old, the default freshness window, so positions would
  // turn stale while a test ran. An hour holds them still: only the silent collars' are stale.
  test.use({ environment: { Monitoring__LocationFreshnessMinutes: '60' } });

  test('draws markers and paddocks, and says which positions are stale or missing', async ({
    app,
    page,
  }) => {
    const positions = await app.get<Positions>('/api/v1/map/positions');
    await page.goto('/map');
    const main = page.locator('main');

    await expect(page.locator('.pt-map-marker')).toHaveCount(positions.items.length);
    await expect(page.locator('path.leaflet-interactive').first()).toBeVisible();
    await expect(main).toContainText(
      `${positions.items.length.toString()} of ${positions.activeAnimals.toString()} animals shown.`,
    );
    await expect(main).toContainText(
      `${positions.withoutLocation.toString()} not shown: no known location.`,
    );
    const stale = positions.items.filter((item) => item.isStale).length;
    expect(stale).toBeGreaterThan(0);
    await expect(main).toContainText(`${stale.toString()} with a stale location.`);
    // Stale markers differ in shape, not only colour (BR-013).
    await expect(page.locator('.pt-map-marker.is-stale')).toHaveCount(stale);
    await expect(page.locator('.pt-map-marker.is-stale path').first()).toBeAttached();
  });

  test('selects an animal and a paddock from the map', async ({ app, page }) => {
    await page.goto('/map');
    const panel = page.getByRole('heading', { level: 2 }).filter({ hasText: /^\s*LV-/ });

    await page.locator('.pt-map-marker').last().click();
    await expect(panel).toBeVisible();
    await expect(page.getByRole('link', { name: 'Movement history' })).toBeVisible();

    // A paddock is selected by clicking inside its shape, away from its animals.
    await page.getByRole('checkbox', { name: 'Animals', exact: true }).uncheck();
    await expect(page.locator('.pt-map-marker')).toHaveCount(0);
    await page.locator('path.leaflet-interactive').first().click();
    const names = app.query<{ Name: string }>('SELECT Name FROM Paddocks').map((row) => row.Name);
    await expect(
      page.getByRole('heading', { level: 2, name: new RegExp(`^(${names.join('|')})$`) }),
    ).toBeVisible();
    await expect(page.getByRole('link', { name: 'Paddock details' })).toBeVisible();
  });

  test('offers the same by keyboard, through lists beside the map', async ({ app, page }) => {
    const { identifier, paddock, paddockName } = healthyAnimal(app);
    await page.goto('/map');

    const find = page.getByRole('searchbox', { name: 'Find by ID or name' });
    await find.fill(identifier);
    const entry = page.getByRole('button', { name: new RegExp(`^${identifier}\\b`) });
    await entry.focus();
    await page.keyboard.press('Enter');
    const heading = page.getByRole('heading', { level: 2, name: identifier });
    await expect(heading).toBeFocused();
    await expect(page.locator('main')).toContainText('Current location.');
    await page.keyboard.press('Escape');
    await expect(heading).toHaveCount(0);
    await expect(entry).toBeFocused();

    const listed = page
      .getByRole('region', { name: 'Paddocks' })
      .getByRole('button', { name: new RegExp(paddockName) });
    await listed.focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { level: 2, name: paddockName })).toBeFocused();
    const assigned = app.count(
      'PaddockAssignments WHERE PaddockId = ? AND EndedAt IS NULL',
      paddock,
    );
    await expect(page.locator('main')).toContainText(String(assigned));
  });

  test('shows stale positions only, on request', async ({ page }) => {
    await page.goto('/map');
    await page.getByRole('checkbox', { name: 'Stale locations only' }).check();

    const entries = page.getByRole('list', { name: 'Animals on the map' }).getByRole('button');
    await expect(entries.first()).toContainText('Stale, last seen');
    await expect(entries.filter({ hasText: 'Current,' })).toHaveCount(0);
    await entries.first().click();
    await expect(page.locator('main')).toContainText('Stale location.');
  });

  test('keeps an animal’s history across a change of collar, in farm time (BR-004, BR-012)', async ({
    app,
    page,
  }) => {
    // The first seeded animals were given another collar half an hour ago.
    const { Id: animal } = app.one<{ Id: number }>(
      "SELECT Id FROM Livestock WHERE Identifier = 'LV-0002'",
    );
    const worn = app.query<{ DeviceIdentifier: string }>(
      `SELECT d.DeviceIdentifier FROM DeviceAssignments a JOIN Devices d ON d.Id = a.DeviceId
        WHERE a.LivestockId = ? ORDER BY a.Id`,
      animal,
    );
    expect(worn).toHaveLength(2);

    await page.goto(`/map?animal=${animal.toString()}`);
    await page.getByRole('link', { name: 'Movement history' }).click();

    await expect(page.getByRole('heading', { level: 1 })).toContainText('LV-0002');
    const table = page.getByRole('group', { name: 'Readings table' });
    for (const { DeviceIdentifier } of worn) {
      await expect(table).toContainText(DeviceIdentifier);
    }
    // Stored in UTC and shown in the farm's zone, whatever the browser's own is.
    await expect(table.locator('tbody td').first()).toContainText(/AE[DS]T/);
    await expect(table.locator('tbody tr')).toHaveCount(
      app.count('Telemetry WHERE LivestockId = ?', animal),
    );
    await page.getByRole('link', { name: 'Back to the farm map' }).click();
    await expect(page).toHaveURL(new RegExp(`/map\\?animal=${animal.toString()}`));
  });
});
