import { expect, Locator, Page } from '@playwright/test';

/** Picks from a Material select, found by its label. */
export async function choose(page: Page, label: string, option: string | RegExp): Promise<void> {
  const choice = page.getByRole('option', { name: option });
  // A select whose options have not arrived yet does not open, so ask until it does.
  await expect(async () => {
    await page.getByRole('combobox', { name: label }).click();
    await expect(choice).toBeVisible({ timeout: 1000 });
  }).toPass();
  await choice.click();
}

/** The body rows of the only table on the page. */
export const rows = (page: Page): Locator => page.locator('main tbody tr');

export interface Corner {
  readonly latitude: number;
  readonly longitude: number;
}

/** The fields of one boundary point in the paddock editor. */
export const point = (page: Page, number: number): Locator =>
  page.getByRole('group', { name: `Point ${number.toString()}`, exact: true });

/** Types a boundary point by point, which needs no pointer. The editor starts with three. */
export async function typeBoundary(page: Page, corners: readonly Corner[]): Promise<void> {
  for (const [index, corner] of corners.entries()) {
    if ((await point(page, index + 1).count()) === 0) {
      await page.getByRole('button', { name: 'Add point' }).click();
    }
    await point(page, index + 1)
      .getByLabel('Latitude')
      .fill(corner.latitude.toString());
    await point(page, index + 1)
      .getByLabel('Longitude')
      .fill(corner.longitude.toString());
  }
}
