import { Location } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { appConfig } from './app.config';
import { routes } from './app.routes';
import { provideFakeApi } from './testing/fake-api';

describe('routes', () => {
  async function visit(url: string) {
    TestBed.configureTestingModule({ providers: [appConfig.providers, provideFakeApi()] });
    const harness = await RouterTestingHarness.create(url);
    const element = harness.routeNativeElement;
    if (!element) {
      throw new Error(`Nothing was rendered for ${url}`);
    }
    return { harness, element, router: TestBed.inject(Router) };
  }

  it('redirects the root address to the dashboard', async () => {
    const { router } = await visit('/');

    expect(router.url).toBe('/dashboard');
  });

  it.each([
    ['/dashboard', 'Farm overview'],
    ['/livestock', 'Livestock'],
    ['/devices', 'Devices'],
    ['/map', 'Farm map'],
    ['/paddocks', 'Paddocks'],
    ['/alerts', 'Alerts'],
    ['/settings', 'Settings'],
  ])('lazy loads %s with its heading and document title', async (url, heading) => {
    const { element } = await visit(url);

    expect(element.querySelector('h1')?.textContent).toBe(heading);
    expect(TestBed.inject(Title).getTitle()).toBe(`${heading} · PastureTrack`);
  });

  it('opens one animal at its own address', async () => {
    const { element } = await visit('/livestock/1');

    expect(element.querySelector('a')?.textContent).toContain('Back to livestock');
    expect(TestBed.inject(Title).getTitle()).toBe('Livestock detail · PastureTrack');
  });

  it.each([
    ['/livestock/new', 'Register animal'],
    ['/livestock/1/edit', 'Edit animal'],
    ['/devices/new', 'Register device'],
    ['/devices/1/edit', 'Edit device'],
    ['/livestock/1/collar/assign', 'Assign collar'],
    ['/livestock/1/collar/replace', 'Replace collar'],
    ['/livestock/1/collar/remove', 'Remove collar'],
    ['/devices/1/assign', 'Assign to an animal'],
    ['/devices/1/unassign', 'Remove from animal'],
    ['/livestock/1/history', 'Collar history'],
    ['/devices/1/history', 'Assignment history'],
  ])('opens the page at %s', async (url, title) => {
    const { element } = await visit(url);

    expect(element.querySelector('h1')?.textContent).toBe(title);
    expect(TestBed.inject(Title).getTitle()).toBe(`${title} · PastureTrack`);
  });

  it('opens one collar at its own address', async () => {
    const { element } = await visit('/devices/1');

    expect(element.querySelector('a')?.textContent).toContain('Back to devices');
    expect(TestBed.inject(Title).getTitle()).toBe('Device detail · PastureTrack');
  });

  it('loads every area lazily', () => {
    const pages = routes.filter((route) => !route.redirectTo);

    expect(pages.every((route) => route.loadComponent && !route.component)).toBe(true);
  });

  it('shows a not-found page for an unknown address, keeping the address', async () => {
    const { element, router } = await visit('/no/such/page');

    expect(element.querySelector('h1')?.textContent).toBe('Page not found');
    expect(router.url).toBe('/no/such/page');
  });

  it('returns to the dashboard from the not-found page', async () => {
    const { harness, element } = await visit('/missing');

    element.querySelector<HTMLAnchorElement>('a[href="/dashboard"]')?.click();
    await harness.fixture.whenStable();

    expect(TestBed.inject(Location).path()).toBe('/dashboard');
  });
});
