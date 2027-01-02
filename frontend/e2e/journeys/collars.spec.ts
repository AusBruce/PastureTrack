import { healthyAnimal } from '../support/data';
import { App, expect, test } from '../support/fixtures';

interface Worn {
  readonly LivestockId: number;
  readonly EndedAt: string | null;
}

const assignments = (app: App, collar: string) =>
  app.query<Worn>(
    `SELECT a.LivestockId, a.EndedAt FROM DeviceAssignments a JOIN Devices d ON d.Id = a.DeviceId
      WHERE d.DeviceIdentifier = ? ORDER BY a.Id`,
    collar,
  );

const readings = (app: App, collar: string) =>
  app.query<{ LivestockId: number | null }>(
    `SELECT t.LivestockId FROM Telemetry t JOIN Devices d ON d.Id = t.DeviceId
      WHERE d.DeviceIdentifier = ? ORDER BY t.Id`,
    collar,
  );

/** One report from one collar, through the same ingestion as the timed simulator. */
async function report(app: App, deviceIdentifier: string): Promise<void> {
  const answer = await app.request('POST', '/api/v1/simulator/scenarios', {
    deviceIdentifier,
    scenario: 'Normal',
  });
  expect(answer.status).toBe(200);
}

// Journey 4 of PT-025.
test.describe('Collar management', () => {
  test('registers, labels, assigns, replaces and removes a collar, keeping who wore what', async ({
    app,
    page,
  }) => {
    const { animal, identifier, device: previous } = healthyAnimal(app);

    await test.step('register a collar, which awaits its first signal (BR-002)', async () => {
      await page.goto('/devices/new');
      // A seeded identifier, but for case and spaces, is refused.
      await page.getByRole('textbox', { name: 'Device ID' }).fill(' col-1001 ');
      await page.getByRole('button', { name: 'Register device' }).click();
      await expect(page.locator('mat-error')).toContainText(/already/i);
      expect(app.count("Devices WHERE NormalisedIdentifier = 'COL-1001'")).toBe(1);

      await page.getByRole('textbox', { name: 'Device ID' }).fill('COL-9001');
      await page.getByRole('button', { name: 'Register device' }).click();
      await expect(page.getByRole('heading', { level: 1 })).toContainText('COL-9001');
      await expect(page.getByRole('region', { name: 'Device details' })).toContainText(
        'Awaiting first signal',
      );
    });

    await test.step('edit its label', async () => {
      await page.getByRole('link', { name: 'Edit device' }).click();
      await page.getByRole('textbox', { name: 'Label (optional)' }).fill('Spare from the shed');
      await page.getByRole('button', { name: 'Save changes' }).click();
      await expect(page.getByRole('region', { name: 'Device details' })).toContainText(
        'Spare from the shed',
      );
    });

    await test.step('replace the animal’s collar with it, in one change (BR-003)', async () => {
      await page.goto(`/livestock/${animal.toString()}`);
      await page.getByRole('link', { name: 'Replace collar' }).click();
      await page.getByRole('searchbox', { name: 'Search by ID or label' }).fill('COL-9001');
      await page.getByRole('radio', { name: /COL-9001/ }).check();
      await page.getByRole('button', { name: 'Review' }).click();
      await expect(page.getByRole('heading', { name: 'Review replacement' })).toBeFocused();
      expect(assignments(app, 'COL-9001')).toEqual([]);
      await page.getByRole('button', { name: 'Replace collar' }).click();

      await expect(page).toHaveURL(new RegExp(`/livestock/${animal.toString()}$`));
      await expect(page.getByRole('region', { name: 'Animal details' })).toContainText('COL-9001');
      expect(assignments(app, 'COL-9001')).toEqual([{ LivestockId: animal, EndedAt: null }]);
      expect(assignments(app, previous).at(-1)?.EndedAt).not.toBeNull();
      expect(app.count('DeviceAssignments WHERE LivestockId = ? AND EndedAt IS NULL', animal)).toBe(
        1,
      );
    });

    await test.step('a reading now belongs to the animal (BR-004)', async () => {
      await report(app, 'COL-9001');
      expect(readings(app, 'COL-9001')).toEqual([{ LivestockId: animal }]);
    });

    await test.step('remove it, from the collar’s side', async () => {
      const { Id } = app.one<{ Id: number }>(
        "SELECT Id FROM Devices WHERE DeviceIdentifier = 'COL-9001'",
      );
      await page.goto(`/devices/${Id.toString()}`);
      await page.getByRole('link', { name: 'Remove from animal' }).click();
      await page.getByRole('button', { name: 'Remove from animal' }).click();
      await expect(page.getByRole('region', { name: 'Device details' })).toContainText(
        'Unassigned',
      );
      expect(assignments(app, 'COL-9001').at(-1)?.EndedAt).not.toBeNull();
    });

    await test.step('give it back from the collar’s side', async () => {
      await page.getByRole('link', { name: 'Assign to an animal' }).click();
      await page.getByRole('searchbox', { name: /Search/ }).fill(identifier);
      await page.getByRole('radio', { name: new RegExp(identifier) }).check();
      await page.getByRole('button', { name: 'Review' }).click();
      await page.getByRole('button', { name: 'Assign collar' }).click();
      await expect(page.getByRole('region', { name: 'Device details' })).toContainText(identifier);
    });

    await test.step('history shows both periods, and old readings have not moved', async () => {
      await page.getByRole('link', { name: 'View assignment history' }).click();
      await expect(page.locator('main').getByRole('link', { name: identifier })).toHaveCount(2);
      expect(readings(app, 'COL-9001')).toEqual([{ LivestockId: animal }]);
      expect(assignments(app, 'COL-9001')).toHaveLength(2);
      expect(readings(app, previous).every((reading) => reading.LivestockId !== null)).toBe(true);
    });
  });
});
