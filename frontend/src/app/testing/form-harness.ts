import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { Provider } from '@angular/core';
import { provideRouter, Router, Routes } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { expect, vi } from 'vitest';
import { appConfig } from '../app.config';
import { provideFakeBreakpoints } from './fake-breakpoints';

/** A routed page with a form, and the requests it makes. Needs fake timers. */
export async function openForm(
  routes: Routes,
  url: string,
  compact = false,
  providers: Provider[] = [],
) {
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      provideRouter(routes),
      provideFakeBreakpoints(compact).provider,
      provideHttpClient(),
      provideHttpClientTesting(),
      providers,
    ],
  });
  const harness = await RouterTestingHarness.create();
  const router = TestBed.inject(Router);
  const http = TestBed.inject(HttpTestingController);
  router.setUpLocationChangeListener();
  // Attached, so that focus can be observed.
  document.body.appendChild(harness.fixture.nativeElement as HTMLElement);

  // A navigation the page starts itself takes a few turns of promises and short timers.
  const settle = async () => {
    for (let turn = 0; turn < 3; turn++) {
      await vi.advanceTimersByTimeAsync(20);
      TestBed.tick();
    }
  };
  await router.navigateByUrl(url);
  await settle();

  const element = (): HTMLElement => {
    const rendered = harness.routeNativeElement;
    if (!rendered) {
      throw new Error('Nothing is rendered');
    }
    return rendered;
  };
  const find = (selector: string): HTMLElement => {
    const found = element().querySelector<HTMLElement>(selector);
    if (!found) {
      throw new Error(`No ${selector}`);
    }
    return found;
  };
  const flat = (node: Node) => (node.textContent ?? '').replace(/\s+/g, ' ').trim();
  const open = (method: string, path: string) =>
    http.match((r) => r.method === method && r.url === path).filter((r) => !r.cancelled);
  const one = (method: string, path: string) => {
    const found = open(method, path);
    expect(found).toHaveLength(1);
    return found[0];
  };

  return {
    http,
    element,
    find,
    /** The routed component, to call a handler without going through its button. */
    component: (): unknown => harness.routeDebugElement?.componentInstance,
    /** The routed component's element tree, to reach a child such as the map. */
    debug: () => {
      const routed = harness.routeDebugElement;
      if (!routed) {
        throw new Error('Nothing is rendered');
      }
      return routed;
    },
    settle,
    open,
    one,
    page: () => flat(element()),
    text: (selector: string) => [...element().querySelectorAll(selector)].map(flat),
    url: () => TestBed.inject(Location).path(),
    /** For a navigation the page starts itself, which nothing here can await. */
    arrive: async (path: string) => {
      await vi.waitFor(() => {
        expect(TestBed.inject(Location).path()).toBe(path);
      });
      await settle();
    },
    go: async (to: string) => {
      await router.navigateByUrl(to);
      await settle();
    },
    answer: async (method: string, path: string, body: object, status = 200) => {
      one(method, path).flush(body, { status, statusText: 'x' });
      await settle();
    },
    lose: async (method: string, path: string) => {
      one(method, path).error(new ProgressEvent('error'));
      await settle();
    },
    type: async (field: string, value: string) => {
      const input = find(`input[formcontrolname="${field}"]`) as HTMLInputElement;
      input.value = value;
      input.dispatchEvent(new Event('input'));
      input.dispatchEvent(new Event('blur'));
      await settle();
    },
    choose: async (label: string) => {
      find('mat-select').click();
      await settle();
      const option = [...document.querySelectorAll<HTMLElement>('mat-option')].find(
        (o) => flat(o) === label,
      );
      option?.click();
      await settle();
    },
    submit: async () => {
      find('form').dispatchEvent(new Event('submit'));
      await settle();
    },
    click: async (label: string) => {
      const button = [...element().querySelectorAll('button')].find((b) => flat(b) === label);
      expect(button, label).toBeDefined();
      button?.click();
      await settle();
    },
    focused: () => document.activeElement,
    destroy: () => {
      (harness.fixture.nativeElement as HTMLElement).remove();
    },
  };
}
