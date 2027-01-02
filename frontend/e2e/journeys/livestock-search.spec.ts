import { expect, test } from '../support/fixtures';
import { choose, rows } from '../support/ui';

// Journey 2 of PT-025.
test.describe('Livestock search and navigation', () => {
  test('searches once the typing pauses', async ({ page }) => {
    const searches: string[] = [];
    page.on('request', (request) => {
      const url = new URL(request.url());
      if (url.pathname === '/api/v1/livestock' && url.searchParams.has('search')) {
        searches.push(url.searchParams.get('search') ?? '');
      }
    });
    await page.goto('/livestock');
    await expect(rows(page)).toHaveCount(25);

    const box = page.getByRole('searchbox', { name: 'Search by animal ID or name' });
    await box.pressSequentially('LV-0042', { delay: 30 });

    await expect(rows(page)).toHaveCount(1);
    await expect(rows(page)).toContainText('LV-0042');
    await expect(page).toHaveURL(/search=LV-0042/);
    expect(searches).toEqual(['LV-0042']);
  });

  test('combines filters, sorts and pages, and restores all of it on the way back and on reload', async ({
    app,
    page,
  }) => {
    await page.goto('/livestock');
    await choose(page, 'Type', 'Cattle');
    await choose(page, 'Paddock', 'North Ridge');
    await page.getByRole('button', { name: /^Animal ID/ }).click();
    await expect(page).toHaveURL(/sort=-identifier/);
    // What the database says the second page holds.
    const matching = app
      .query<{ Identifier: string }>(
        `SELECT l.Identifier FROM Livestock l
           JOIN PaddockAssignments pa ON pa.LivestockId = l.Id AND pa.EndedAt IS NULL
           JOIN Paddocks p ON p.Id = pa.PaddockId
          WHERE l.ArchivedAt IS NULL AND l.Type = 'Cattle' AND p.Name = 'North Ridge'
          ORDER BY l.Identifier DESC`,
      )
      .map((row) => row.Identifier);
    const secondPage = matching.slice(25, 50);
    expect(secondPage.length).toBeGreaterThan(0);
    await expect(page.getByRole('region', { name: 'Results' })).toContainText(
      String(matching.length),
    );
    await page.getByRole('button', { name: 'Next page' }).click();
    await expect(page).toHaveURL(/page=2/);
    await expect(rows(page).locator('th')).toHaveText(secondPage);
    const address = page.url();

    await rows(page).first().getByRole('link').click();
    await expect(page.getByRole('heading', { level: 1 })).toContainText(secondPage.at(0) ?? '');
    await page.getByRole('link', { name: 'Back to livestock' }).click();

    await expect(page).toHaveURL(address);
    await expect(rows(page).locator('th')).toHaveText(secondPage);

    await page.reload();
    await expect(page).toHaveURL(address);
    await expect(rows(page).locator('th')).toHaveText(secondPage);
    await expect(page.getByRole('combobox', { name: 'Type' })).toHaveText(/Cattle/);
  });

  test('says when nothing matches and offers the way back', async ({ page }) => {
    await page.goto('/livestock?search=no-such-animal');

    await page.getByRole('button', { name: 'Show all livestock' }).click();

    await expect(rows(page)).toHaveCount(25);
  });
});
