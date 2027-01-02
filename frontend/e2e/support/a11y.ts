import AxeBuilder from '@axe-core/playwright';
import { Page } from '@playwright/test';
import { expect } from './fixtures';

/** The widths checked for NFR-002; 360, 768 and 1280 are the ones it names. */
export const WIDTHS = [1440, 1280, 768, 390, 360, 320] as const;

/**
 * Every default axe rule, plus the WCAG 2.2 target size rule it leaves off. Any violation fails,
 * whatever its impact, and no rule is switched off. A passing scan is not proof of conformance.
 */
export async function expectNoViolations(page: Page, state: string): Promise<void> {
  // A dialog or drawer still fading in would be measured as paler than it is.
  await page.waitForFunction(() =>
    document
      .getAnimations()
      .every(
        (animation) =>
          animation.playState !== 'running' ||
          animation.effect?.getComputedTiming().iterations === Infinity,
      ),
  );
  const { violations } = await new AxeBuilder({ page })
    .options({ rules: { 'target-size': { enabled: true } } })
    .analyze();
  expect(
    violations.map(({ id, impact, nodes }) => ({
      state,
      id,
      impact,
      at: nodes.slice(0, 3).map((node) => node.target.join(' ')),
    })),
  ).toEqual([]);
}

/** Nothing may make the page itself scroll sideways; tables scroll inside their own regions. */
export async function expectNoSidewaysScroll(page: Page, state: string): Promise<void> {
  await expect
    .poll(
      () =>
        page.evaluate(() =>
          [
            document.documentElement,
            document.querySelector('mat-sidenav-content'),
            document.querySelector('main'),
          ]
            .filter((element) => element !== null)
            .filter((element) => element.scrollWidth > element.clientWidth)
            .map((element) =>
              [element.tagName, element.scrollWidth, element.clientWidth].join(' '),
            ),
        ),
      { message: state },
    )
    .toEqual([]);
}
