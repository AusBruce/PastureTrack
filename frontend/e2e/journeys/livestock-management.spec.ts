import { healthyAnimal, LivestockRecord } from '../support/data';
import { expect, test } from '../support/fixtures';
import { choose } from '../support/ui';

// Journey 3 of PT-025.
test.describe('Livestock management', () => {
  test('requires the fields, refuses a duplicate identifier, then registers (BR-001)', async ({
    app,
    page,
  }) => {
    await page.goto('/livestock/new');
    const id = page.getByRole('textbox', { name: 'Animal ID' });
    const save = page.getByRole('button', { name: 'Register animal' });

    await save.click();
    await expect(page.locator('mat-error')).toHaveCount(2);

    // The same identifier as a seeded animal, but for case and spaces.
    await id.fill('  lv-0001 ');
    await choose(page, 'Type', 'Sheep');
    await save.click();
    await expect(page.locator('mat-error')).toContainText(/already/i);
    expect(app.count("Livestock WHERE NormalisedIdentifier = 'LV-0001'")).toBe(1);

    await id.fill('LV-9001');
    await page.getByRole('textbox', { name: 'Name (optional)' }).fill('Bramble');
    await save.click();

    await expect(page).toHaveURL(/\/livestock\/\d+/);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('LV-9001');
    await expect(page.getByRole('region', { name: 'Animal details' })).toContainText('Bramble');
    expect(app.count("Livestock WHERE Identifier = 'LV-9001' AND Type = 'Sheep'")).toBe(1);
  });

  test('keeps the entries when someone else saved first, and lets the person decide', async ({
    app,
    page,
  }) => {
    const { animal } = healthyAnimal(app);
    const record = await app.get<LivestockRecord>(`/api/v1/livestock/${animal.toString()}`);
    await page.goto(`/livestock/${animal.toString()}/edit`);
    const name = page.getByRole('textbox', { name: 'Name (optional)' });
    await name.fill('Mine');

    const theirs = await app.request('PUT', `/api/v1/livestock/${animal.toString()}`, {
      type: 'Cattle',
      name: 'Theirs',
      version: record.version,
    });
    expect(theirs.status).toBe(200);
    await page.getByRole('button', { name: 'Save changes' }).click();

    await expect(
      page.getByRole('heading', { name: 'Someone else changed this animal' }),
    ).toBeVisible();
    await expect(name).toHaveValue('Mine');
    expect(app.one<{ Name: string }>('SELECT Name FROM Livestock WHERE Id = ?', animal).Name).toBe(
      'Theirs',
    );

    await page.getByRole('button', { name: /keep my|save my|mine/i }).click();
    await expect(page).toHaveURL(new RegExp(`/livestock/${animal.toString()}$`));
    expect(app.one<{ Name: string }>('SELECT Name FROM Livestock WHERE Id = ?', animal).Name).toBe(
      'Mine',
    );
  });

  test('archives an animal after confirmation and keeps its history', async ({ app, page }) => {
    const { animal, identifier, collar, device } = healthyAnimal(app);
    const before = app.count('Livestock WHERE ArchivedAt IS NULL');
    await page.goto(`/livestock/${animal.toString()}`);

    await page.getByRole('button', { name: 'Archive animal' }).click();
    const dialog = page.getByRole('dialog', { name: `Archive ${identifier}?` });
    await expect(dialog).toContainText(`Collar ${device} is removed`);
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    await expect(page.getByRole('button', { name: 'Archive animal' })).toBeFocused();
    expect(app.count('Livestock WHERE ArchivedAt IS NULL')).toBe(before);

    await page.getByRole('button', { name: 'Archive animal' }).click();
    await page
      .getByRole('dialog')
      .getByRole('button', { name: /^Archive/ })
      .click();

    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByRole('region', { name: 'Animal details' })).toContainText(/archived/i);
    await expect(page.getByRole('button', { name: 'Archive animal' })).toHaveCount(0);
    expect(app.count('Livestock WHERE ArchivedAt IS NULL')).toBe(before - 1);
    expect(app.count('DeviceAssignments WHERE DeviceId = ? AND EndedAt IS NULL', collar)).toBe(0);
    expect(app.count('PaddockAssignments WHERE LivestockId = ? AND EndedAt IS NULL', animal)).toBe(
      0,
    );

    await page.getByRole('link', { name: 'View collar history' }).click();
    await expect(page.locator('main')).toContainText(device);
    await page.goto(`/livestock/${animal.toString()}/movements`);
    await expect(page.getByRole('heading', { level: 1 })).toContainText(identifier);
  });
});
