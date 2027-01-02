import { healthyAnimal } from '../support/data';
import { App, expect, test } from '../support/fixtures';
import { Corner, point, typeBoundary } from '../support/ui';

// South of the seeded farm, clear of every paddock.
const SQUARE: readonly Corner[] = [
  { latitude: -36.72, longitude: 144.2 },
  { latitude: -36.72, longitude: 144.205 },
  { latitude: -36.724, longitude: 144.205 },
  { latitude: -36.724, longitude: 144.2 },
];

// The square's corners taken across the diagonal, so that two sides cross.
const BOWTIE: readonly Corner[] = [
  { latitude: -36.72, longitude: 144.2 },
  { latitude: -36.724, longitude: 144.205 },
  { latitude: -36.72, longitude: 144.205 },
  { latitude: -36.724, longitude: 144.2 },
];

const stored = (app: App, name: string) =>
  app.one<{ Id: number; BoundaryJson: string; RetiredAt: string | null; Version: number }>(
    'SELECT Id, BoundaryJson, RetiredAt, Version FROM Paddocks WHERE Name = ?',
    name,
  );

const latitudes = (json: string): number[] =>
  (JSON.parse(json) as Corner[]).map((corner) => corner.latitude);

// Journey 6 of PT-025.
test.describe('Paddock management', () => {
  test('creates a boundary by keyboard, edits its points and retires it', async ({ app, page }) => {
    await page.goto('/paddocks/new');
    await page.getByRole('textbox', { name: 'Paddock name' }).fill('Back Forty');
    await typeBoundary(page, SQUARE);
    await page.getByRole('button', { name: 'Create paddock' }).press('Enter');

    await expect(page.getByRole('heading', { level: 1, name: 'Back Forty' })).toBeVisible();
    expect(latitudes(stored(app, 'Back Forty').BoundaryJson)).toEqual(
      SQUARE.map((corner) => corner.latitude),
    );

    await page.getByRole('link', { name: 'Edit paddock' }).click();
    await point(page, 3).getByLabel('Latitude').fill('-36.726');
    await page.getByRole('button', { name: 'Insert after point 4' }).click();
    await point(page, 5).getByLabel('Latitude').fill('-36.722');
    await point(page, 5).getByLabel('Longitude').fill('144.199');
    await page.getByRole('button', { name: 'Remove point 2' }).click();
    await page.getByRole('button', { name: 'Save changes' }).click();

    await expect(page.getByRole('heading', { level: 1, name: 'Back Forty' })).toBeVisible();
    expect(latitudes(stored(app, 'Back Forty').BoundaryJson)).toEqual([
      -36.72, -36.726, -36.724, -36.722,
    ]);

    await page.getByRole('button', { name: 'Retire paddock' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Retire paddock' }).click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect.poll(() => stored(app, 'Back Forty').RetiredAt).not.toBeNull();
    await page.goto('/paddocks');
    await expect(page.getByRole('list', { name: 'Paddocks' })).toContainText('North Ridge');
    await expect(page.getByRole('list', { name: 'Paddocks' })).not.toContainText('Back Forty');
  });

  test('draws a boundary by clicking the map', async ({ app, page }) => {
    await page.goto('/paddocks/new');
    await page.getByRole('textbox', { name: 'Paddock name' }).fill('Drawn');
    const map = page.getByRole('region', { name: /map/i });
    // Loaded and framed on the farm before the first click means anything.
    await expect(map.locator('path.leaflet-interactive').first()).toBeAttached();
    await map.scrollIntoViewIfNeeded();
    const box = await map.boundingBox();
    if (!box) {
      throw new Error('The map has no size.');
    }
    const clicks: readonly (readonly [number, number])[] = [
      [0.15, 0.3],
      [0.35, 0.3],
      [0.25, 0.7],
    ];
    for (const [index, [x, y]] of clicks.entries()) {
      await map.click({ position: { x: box.width * x, y: box.height * y } });
      await expect(point(page, index + 1).getByLabel('Latitude')).not.toHaveValue('');
    }
    await page.getByRole('button', { name: 'Create paddock' }).click();

    await expect(page.getByRole('heading', { level: 1, name: 'Drawn' })).toBeVisible();
    expect(latitudes(stored(app, 'Drawn').BoundaryJson)).toHaveLength(3);
  });

  for (const [what, corners, said] of [
    ['a self-intersecting', BOWTIE, 'crosses or touches'],
    [
      'a zero-area',
      [
        { latitude: -36.72, longitude: 144.2 },
        { latitude: -36.721, longitude: 144.201 },
        { latitude: -36.722, longitude: 144.202 },
      ],
      'no area',
    ],
  ] as const) {
    test(`refuses ${what} boundary (BR-009)`, async ({ app, page }) => {
      const paddocks = app.count('Paddocks');
      await page.goto('/paddocks/new');
      await page.getByRole('textbox', { name: 'Paddock name' }).fill('Crooked');
      await typeBoundary(page, corners);
      await page.getByRole('button', { name: 'Create paddock' }).click();

      await expect(page.getByRole('alert').filter({ hasText: said })).toBeVisible();
      await expect(page).toHaveURL(/\/paddocks\/new$/);
      expect(app.count('Paddocks')).toBe(paddocks);
    });
  }

  test('protects the other person’s change when two edit at once', async ({
    app,
    page,
    anotherPage,
  }) => {
    const { paddock, paddockName } = healthyAnimal(app);
    const other = await anotherPage();
    const name = (on: typeof page) => on.getByRole('textbox', { name: 'Paddock name' });
    await page.goto(`/paddocks/${paddock.toString()}/edit`);
    await other.goto(`/paddocks/${paddock.toString()}/edit`);
    await expect(name(page)).toHaveValue(paddockName);
    await expect(name(other)).toHaveValue(paddockName);

    await name(other).fill('Theirs');
    await other.getByRole('button', { name: 'Save changes' }).click();
    await expect(other.getByRole('heading', { level: 1, name: 'Theirs' })).toBeVisible();

    await name(page).fill('Mine');
    await page.getByRole('button', { name: 'Save changes' }).click();

    await expect(
      page.getByRole('heading', { name: 'Someone else changed this paddock' }),
    ).toBeVisible();
    await expect(name(page)).toHaveValue('Mine');
    expect(stored(app, 'Theirs').Id).toBe(paddock);
    await page.getByRole('button', { name: 'Save my changes instead' }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Mine' })).toBeVisible();
    expect(stored(app, 'Mine').Id).toBe(paddock);
  });

  test('refuses to retire a paddock that animals are assigned to (BR-011)', async ({
    app,
    page,
  }) => {
    const { paddock, paddockName } = healthyAnimal(app);
    await page.goto(`/paddocks/${paddock.toString()}`);

    await page.getByRole('button', { name: 'Retire paddock' }).click();
    const confirm = page.getByRole('dialog').getByRole('button', { name: 'Retire paddock' });
    if ((await confirm.count()) > 0) {
      await confirm.click();
    }

    const assigned = app.count(
      'PaddockAssignments WHERE PaddockId = ? AND EndedAt IS NULL',
      paddock,
    );
    await expect(page.getByRole('alert').filter({ hasText: String(assigned) })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Move or unassign these animals' })).toBeVisible();
    expect(stored(app, paddockName).RetiredAt).toBeNull();
  });
});
