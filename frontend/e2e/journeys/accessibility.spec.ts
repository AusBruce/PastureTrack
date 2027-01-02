import { Page } from '@playwright/test';
import { expectNoSidewaysScroll, expectNoViolations, WIDTHS } from '../support/a11y';
import { healthyAnimal, simulate } from '../support/data';
import { App, expect, test } from '../support/fixtures';

/** Every route, with the ids of an animal, its collar and its paddock filled in. */
const PAGES = [
  '/dashboard',
  '/livestock',
  '/livestock/new',
  '/livestock/{animal}',
  '/livestock/{animal}/edit',
  '/livestock/{animal}/collar/replace',
  '/livestock/{animal}/collar/remove',
  '/livestock/{animal}/history',
  // Once reported duplicate landmarks (`landmark-unique`); the scan below covers it.
  '/livestock/{animal}/movements',
  '/devices',
  '/devices/new',
  '/devices/{collar}',
  '/devices/{collar}/edit',
  '/devices/{collar}/unassign',
  '/devices/{collar}/history',
  '/map',
  '/map?animal={animal}',
  '/paddocks',
  '/paddocks/new',
  '/paddocks/assign',
  '/paddocks/{paddock}',
  '/paddocks/{paddock}/edit',
  '/alerts',
  '/alerts?type=LowBattery&status=Resolved',
  '/settings',
  '/nowhere',
] as const;

async function settled(page: Page): Promise<void> {
  await expect(page.locator('main h1')).toBeVisible();
  await expect(page.getByText(/Loading/).filter({ visible: true })).toHaveCount(0);
  await expect(page.locator('main mat-progress-bar, main mat-spinner')).toHaveCount(0);
}

async function check(page: Page, state: string, widths: readonly number[] = WIDTHS): Promise<void> {
  for (const width of widths) {
    await page.setViewportSize({ width, height: 900 });
    const at = `${state} at ${width.toString()}px`;
    await expectNoSidewaysScroll(page, at);
    await expectNoViolations(page, at);
  }
}

function fill(app: App, path: string): string {
  const { animal, collar, paddock } = healthyAnimal(app);
  return path
    .replace('{animal}', animal.toString())
    .replace('{collar}', collar.toString())
    .replace('{paddock}', paddock.toString());
}

test.describe('Accessibility and layout (NFR-002, NFR-006)', () => {
  // Seeded positions would otherwise turn stale part-way through a long test.
  test.use({ environment: { Monitoring__LocationFreshnessMinutes: '60' } });
  test.setTimeout(240_000);

  for (const route of PAGES) {
    test(`${route} has no violations or sideways scrolling at any width`, async ({ app, page }) => {
      await page.goto(fill(app, route));
      await settled(page);
      await check(page, route);
    });
  }

  test('form errors stay readable and announced at narrow widths', async ({ app, page }) => {
    await page.goto('/livestock/new');
    await page.getByRole('button', { name: 'Register animal' }).click();
    await expect(page.locator('mat-error').first()).toBeVisible();
    await check(page, 'animal errors');

    await page.goto('/paddocks/new');
    await page.getByRole('button', { name: /Create paddock/ }).click();
    await expect(page.locator('mat-error').first()).toBeVisible();
    await check(page, 'paddock errors');

    await page.goto('/settings');
    await page.getByRole('spinbutton', { name: 'Low battery threshold (%)' }).fill('200');
    await page.getByRole('spinbutton', { name: 'Offline after (minutes)' }).fill('0');
    await page.getByRole('spinbutton', { name: 'Offline after (minutes)' }).blur();
    await expect(page.locator('mat-error')).toHaveCount(2);
    await check(page, `settings errors for ${app.url ? 'both fields' : ''}`);
  });

  test('an unreachable server is shown accessibly', async ({ app, page }) => {
    await page.goto('/dashboard');
    await settled(page);
    await app.stop();
    await expect(page.locator('app-connection-status')).not.toContainText(/: Live\s*$/);
    await check(page, 'connection lost', [1280, 320]);
    await page.goto('about:blank');
  });

  test('dialogs fit a narrow screen, hold focus and give it back', async ({ app, page }) => {
    const { animal, identifier, device } = healthyAnimal(app);
    await simulate(app, device, 'LowBattery');

    const dialogs = [
      {
        path: `/livestock/${animal.toString()}`,
        opener: () => page.getByRole('button', { name: /^Archive/ }),
      },
      {
        path: '/alerts?type=LowBattery&status=Open',
        opener: () => page.getByRole('button', { name: `Acknowledge low battery for ${device}` }),
      },
    ];
    for (const { path, opener } of dialogs) {
      await page.setViewportSize({ width: 320, height: 640 });
      await page.goto(path);
      await settled(page);
      await opener().focus();
      await page.keyboard.press('Enter');
      const dialog = page.getByRole('dialog');
      await expect(dialog).toBeVisible();
      await expectNoViolations(page, `dialog on ${path}`);
      const box = await dialog.boundingBox();
      expect(box && box.x >= 0 && box.x + box.width <= 320, `dialog for ${identifier}`).toBe(true);
      expect(box && box.y >= 0 && box.y + box.height <= 640).toBe(true);

      for (let i = 0; i < 6; i++) {
        await page.keyboard.press('Tab');
        expect(await dialog.evaluate((node) => node.contains(document.activeElement))).toBe(true);
      }
      await page.keyboard.press('Escape');
      await expect(dialog).toHaveCount(0);
      await expect(opener()).toBeFocused();
    }
  });

  /**
   * The phone widths, narrowest last, so that the page is left there. The page must already be at
   * a phone width: crossing from desktop slides the sidebar away, which squeezes the bar meanwhile.
   */
  const oneToolbarRow = async (page: Page) => {
    for (const width of [390, 360, 320]) {
      await page.setViewportSize({ width, height: 800 });
      const rows = await page.locator('mat-toolbar').evaluate((toolbar) => ({
        height: toolbar.getBoundingClientRect().height,
        oneRow: parseFloat(getComputedStyle(toolbar).getPropertyValue('--pt-toolbar-height')),
      }));
      expect(rows.height, `toolbar height at ${width.toString()}px`).toBeLessThanOrEqual(
        rows.oneRow,
      );
    }
  };

  test('the top bar keeps one row on a phone, whatever the connection says', async ({
    app,
    page,
    problems,
  }) => {
    await page.setViewportSize({ width: 390, height: 800 });
    await page.goto('/dashboard');
    const connection = page.locator('app-connection-status');
    await expect(connection).toContainText(/: Live\s*$/);
    await oneToolbarRow(page);

    await app.stop();
    await expect(connection).toContainText('Reconnecting');
    await oneToolbarRow(page);
    problems.length = 0; // the lost connection is the point
  });

  test('the shell is worked from the keyboard', async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 800 });
    await page.goto('/dashboard');
    await settled(page);

    await page.keyboard.press('Tab');
    const skip = page.getByRole('link', { name: 'Skip to main content' });
    await expect(skip).toBeFocused();
    await expect(skip).toBeInViewport();
    await page.keyboard.press('Enter');
    await expect(page.locator('#main-content')).toBeFocused();

    // The menu opens from the keyboard, takes focus, and gives it back on Escape.
    const menu = page.getByRole('button', { name: 'Navigation menu', exact: true });
    await menu.focus();
    await page.keyboard.press('Enter');
    const drawer = page.locator('mat-sidenav');
    await expect
      .poll(() => drawer.evaluate((node) => node.contains(document.activeElement)))
      .toBe(true);
    await page.keyboard.press('Escape');
    await expect(menu).toBeFocused();
  });
});
