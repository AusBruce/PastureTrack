import { TestBed } from '@angular/core/testing';
import { MATERIAL_ANIMATIONS } from '@angular/material/core';
import { vi } from 'vitest';
import { Router } from '@angular/router';
import { appConfig } from '../app.config';
import { provideFakeBreakpoints } from '../testing/fake-breakpoints';
import { ApplicationShell } from './application-shell';
import { provideFakeApi } from '../testing/fake-api';

async function setup({ compact = false, config = undefined as object | undefined } = {}) {
  const breakpoints = provideFakeBreakpoints(compact);
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      provideFakeApi(config ? { '/api/v1/config': config } : {}),
      breakpoints.provider,
      // jsdom runs no CSS transitions, but Material takes animations to be on. A drawer older
      // than 200 ms would then wait for a "transitionend" that never comes.
      { provide: MATERIAL_ANIMATIONS, useValue: { animationsDisabled: true } },
    ],
  });
  const router = TestBed.inject(Router);
  const fixture = TestBed.createComponent(ApplicationShell);
  const element = fixture.nativeElement as HTMLElement;
  document.body.appendChild(element);
  await router.navigateByUrl('/dashboard');
  await fixture.whenStable();

  const query = (selector: string): HTMLElement => {
    const found = element.querySelector<HTMLElement>(selector);
    if (!found) {
      throw new Error(`No element matches ${selector}`);
    }
    return found;
  };
  const links = () => [...element.querySelectorAll<HTMLAnchorElement>('nav a')];
  const link = (label: string): HTMLAnchorElement => {
    const found = links().find((a) => a.textContent.trim() === label);
    if (!found) {
      throw new Error(`No navigation link ${label}`);
    }
    return found;
  };
  const click = async (target: HTMLElement) => {
    target.click();
    await fixture.whenStable();
  };
  const menu = () => query('button[aria-controls="app-navigation"]');
  // MatSidenav marks an opened drawer with this public class.
  const drawerIsOpen = () => query('mat-sidenav').classList.contains('mat-drawer-opened');

  return {
    breakpoints,
    router,
    fixture,
    element,
    query,
    links,
    link,
    click,
    menu,
    drawerIsOpen,
  };
}

describe('ApplicationShell', () => {
  afterEach(() => {
    document.body.replaceChildren();
  });

  it('provides header, primary navigation and main landmarks', async () => {
    const { query } = await setup();

    expect(query('header').textContent).toContain('Willow Creek Farm');
    expect(query('nav').getAttribute('aria-label')).toBe('Primary');
    expect(query('main#main-content').textContent).toContain('Farm overview');
  });

  it('says so when the server is a read-only demonstration, and only then (DA-001)', async () => {
    const writable = await setup();
    expect(writable.element.querySelector('.demo-notice')).toBeNull();
    TestBed.resetTestingModule();
    document.body.replaceChildren();

    const { query } = await setup({
      config: { tiles: null, refreshSeconds: 10, reconcileSeconds: 30, readOnly: true },
    });

    const notice = query('aside[aria-label="About this demonstration"]');
    expect(notice.textContent).toContain('Read-only demo');
    expect(notice.textContent).toContain('All livestock and GPS data is simulated.');
  });

  it('lists the seven areas in order with their destinations', async () => {
    const { links } = await setup();

    expect(links().map((a) => [a.textContent.trim(), a.getAttribute('href')])).toEqual([
      ['Dashboard', '/dashboard'],
      ['Livestock', '/livestock'],
      ['Devices', '/devices'],
      ['Farm Map', '/map'],
      ['Paddocks', '/paddocks'],
      ['Alerts', '/alerts'],
      ['Settings', '/settings'],
    ]);
  });

  it('marks only the active destination with aria-current', async () => {
    const { links, link, click } = await setup();
    const current = () =>
      links()
        .filter((a) => a.getAttribute('aria-current') === 'page')
        .map((a) => a.textContent.trim());

    expect(current()).toEqual(['Dashboard']);
    await click(link('Devices'));
    expect(current()).toEqual(['Devices']);
  });

  it('keeps the sidebar open and hides the menu button in the wide layout', async () => {
    const { element, drawerIsOpen } = await setup();

    expect(drawerIsOpen()).toBe(true);
    expect(element.querySelector('button[aria-controls="app-navigation"]')).toBeNull();
    expect(element.querySelector('mat-sidenav')?.getAttribute('role')).toBe('complementary');
  });

  it('starts closed when compact and exposes the state on the menu button', async () => {
    const { menu, click, drawerIsOpen, query } = await setup({ compact: true });

    expect(drawerIsOpen()).toBe(false);
    expect(menu().getAttribute('aria-label')).toBe('Navigation menu');
    expect(menu().getAttribute('aria-expanded')).toBe('false');

    await click(menu());

    expect(drawerIsOpen()).toBe(true);
    expect(menu().getAttribute('aria-expanded')).toBe('true');
    expect(query('mat-sidenav').getAttribute('role')).toBe('dialog');
  });

  it('closes the drawer with the close button', async () => {
    const { menu, click, drawerIsOpen, query } = await setup({ compact: true });
    await click(menu());

    await click(query('button[aria-label="Close navigation menu"]'));

    expect(drawerIsOpen()).toBe(false);
  });

  it('closes the drawer on Escape', async () => {
    const { menu, click, drawerIsOpen, query, fixture } = await setup({ compact: true });
    await click(menu());

    query('mat-sidenav').dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }),
    );
    await fixture.whenStable();

    expect(drawerIsOpen()).toBe(false);
    expect(menu().getAttribute('aria-expanded')).toBe('false');
  });

  it('closes the drawer and moves focus to the content after choosing a destination', async () => {
    const { menu, click, link, drawerIsOpen, router, query, fixture } = await setup({
      compact: true,
    });
    await click(menu());

    await click(link('Alerts'));
    await fixture.whenStable();

    expect(router.url).toBe('/alerts');
    expect(drawerIsOpen()).toBe(false);
    expect(document.activeElement).toBe(query('main'));
  });

  it('closes the drawer when the current destination is chosen again', async () => {
    const { menu, click, link, drawerIsOpen } = await setup({ compact: true });
    await click(menu());

    await click(link('Dashboard'));

    expect(drawerIsOpen()).toBe(false);
  });

  it('does not reopen the drawer after the viewport is widened and narrowed', async () => {
    const { menu, click, drawerIsOpen, breakpoints, fixture } = await setup({ compact: true });
    await click(menu());

    breakpoints.setCompact(false);
    await fixture.whenStable();
    breakpoints.setCompact(true);
    await fixture.whenStable();

    expect(drawerIsOpen()).toBe(false);
  });

  it('skips to the main content without changing the route', async () => {
    const { query, click, router } = await setup();
    await router.navigateByUrl('/livestock');

    await click(query('.skip-link'));

    expect(document.activeElement).toBe(query('main'));
    expect(router.url).toBe('/livestock');
  });

  describe('focus management', () => {
    it('leaves focus alone when only the query string changes', async () => {
      const { router, link, fixture } = await setup();
      link('Devices').focus();

      await router.navigateByUrl('/dashboard?view=1');
      await fixture.whenStable();

      expect(document.activeElement).toBe(link('Devices'));
    });

    const closeButton = 'button[aria-label="Close navigation menu"]';

    async function openDrawer() {
      const shell = await setup({ compact: true });
      shell.menu().focus();
      await shell.click(shell.menu());
      // MatSidenav moves focus in from timers of its own, which whenStable() does not wait for.
      // Going on before it has would let it take focus back after the drawer is dismissed.
      await vi.waitFor(
        () => {
          expect(shell.query('mat-sidenav').contains(document.activeElement)).toBe(true);
        },
        { timeout: 5000 },
      );
      shell.link('Livestock').focus();
      return shell;
    }

    it('returns focus to the menu button after Escape', async () => {
      const { query, menu, fixture } = await openDrawer();

      query('mat-sidenav').dispatchEvent(
        new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }),
      );
      await fixture.whenStable();

      expect(document.activeElement).toBe(menu());
    });

    it('returns focus to the menu button after the close button', async () => {
      const { query, menu, click } = await openDrawer();

      await click(query(closeButton));

      expect(document.activeElement).toBe(menu());
    });

    it('returns focus to the menu button after a backdrop click', async () => {
      const { query, menu, click } = await openDrawer();
      // A real pointer press on the backdrop takes focus out of the drawer first.
      (document.activeElement as HTMLElement).blur();

      await click(query('.mat-drawer-backdrop'));

      expect(document.activeElement).toBe(menu());
    });

    it('moves focus to the menu button when narrowing hides a focused link', async () => {
      const { link, menu, breakpoints, fixture } = await setup();
      link('Devices').focus();

      breakpoints.setCompact(true);
      await fixture.whenStable();

      expect(document.activeElement).toBe(menu());
    });

    it('moves focus to the content when widening removes the focused control', async () => {
      const { query, breakpoints, fixture } = await openDrawer();
      query(closeButton).focus();

      breakpoints.setCompact(false);
      await fixture.whenStable();

      expect(document.activeElement).toBe(query('main'));
    });

    it('leaves focus in the content when the layout changes', async () => {
      const { query, breakpoints, fixture } = await setup();
      // Let MatSidenav finish its initial opening, which it reports on a timer.
      await new Promise((resolve) => setTimeout(resolve));
      await fixture.whenStable();
      query('main').focus();

      breakpoints.setCompact(true);
      await fixture.whenStable();

      expect(document.activeElement).toBe(query('main'));
    });
  });
});
