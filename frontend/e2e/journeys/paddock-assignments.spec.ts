import { healthyAnimal } from '../support/data';
import { App, expect, test } from '../support/fixtures';
import { choose } from '../support/ui';

const placements = (app: App, livestockId: number) =>
  app.query<{ PaddockId: number; EndedAt: string | null }>(
    'SELECT PaddockId, EndedAt FROM PaddockAssignments WHERE LivestockId = ? ORDER BY Id',
    livestockId,
  );

const named = (app: App, name: string) =>
  app.one<{ Id: number }>('SELECT Id FROM Paddocks WHERE Name = ?', name).Id;

// Journey 7 of PT-025.
test.describe('Livestock paddock assignments', () => {
  test('moves several animals together, then unassigns one, keeping history (BR-005)', async ({
    app,
    page,
  }) => {
    const first = healthyAnimal(app, 0);
    const second = healthyAnimal(app, 1);
    const target = named(app, first.paddockName === 'Hilltop' ? 'River Field' : 'Hilltop');
    const targetName = first.paddockName === 'Hilltop' ? 'River Field' : 'Hilltop';
    await page.goto('/paddocks/assign');
    await choose(page, 'Paddock to assign to', new RegExp(`^${targetName} `));

    const search = page.getByRole('searchbox', { name: 'Search by ID or name' });
    const animals = page.getByRole('list', { name: 'Animals', exact: true });
    for (const { identifier } of [first, second]) {
      await search.fill(identifier);
      await animals.getByRole('checkbox', { name: new RegExp(identifier) }).check();
    }
    await expect(page.getByRole('heading', { name: 'Selected: 2' })).toBeVisible();
    await page.getByRole('button', { name: `Assign 2 to ${targetName}` }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Assign' }).click();

    await expect(page.getByRole('alert')).toContainText(`2 animals assigned to ${targetName}.`);
    for (const { animal, paddock } of [first, second]) {
      const history = placements(app, animal);
      expect(history.map((row) => row.PaddockId)).toEqual([paddock, target]);
      expect(history.map((row) => row.EndedAt === null)).toEqual([false, true]);
    }

    await search.fill(first.identifier);
    await animals.getByRole('checkbox', { name: new RegExp(first.identifier) }).check();
    await page.getByRole('button', { name: 'Remove 1 from paddocks' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Remove' }).click();
    await expect(page.getByRole('alert')).toContainText('1 animal removed from their paddocks.');
    expect(placements(app, first.animal).every((row) => row.EndedAt !== null)).toBe(true);
    expect(placements(app, first.animal)).toHaveLength(2);
  });

  test('changes nothing at all when one of the animals cannot be moved', async ({ app, page }) => {
    const first = healthyAnimal(app, 0);
    const second = healthyAnimal(app, 1);
    const targetName = first.paddockName === 'Hilltop' ? 'River Field' : 'Hilltop';
    await page.goto('/paddocks/assign');
    await choose(page, 'Paddock to assign to', new RegExp(`^${targetName} `));
    const search = page.getByRole('searchbox', { name: 'Search by ID or name' });
    const animals = page.getByRole('list', { name: 'Animals', exact: true });
    for (const { identifier } of [first, second]) {
      await search.fill(identifier);
      await animals.getByRole('checkbox', { name: new RegExp(identifier) }).check();
    }

    // Someone else archives one of them after it was chosen.
    const animal = `/api/v1/livestock/${second.animal.toString()}`;
    const seen = await app.get<{ version: number; collar: { assignmentId: number } }>(animal);
    const archived = await app.request('POST', `${animal}/archive`, {
      version: seen.version,
      expectedAssignmentId: seen.collar.assignmentId,
      expectedPaddockId: second.paddock,
    });
    expect(archived.status).toBe(200);
    await page.getByRole('button', { name: `Assign 2 to ${targetName}` }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Assign' }).click();

    await expect(page.getByRole('alert')).toContainText(second.identifier);
    expect(placements(app, first.animal)).toEqual([{ PaddockId: first.paddock, EndedAt: null }]);
  });
});
