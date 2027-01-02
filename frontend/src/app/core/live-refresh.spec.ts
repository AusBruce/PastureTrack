import { HttpClient, httpResource, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, inject, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { FakeHub } from '../testing/fake-hub';
import { HUB_LINK } from './hub-link';
import { liveRefresh } from './live-refresh';
import { LiveUpdates } from './live-updates';

@Component({ template: '' })
class Host {
  private readonly http = inject(HttpClient);
  readonly id = signal<number | null>(1);
  readonly resource = httpResource<string>(() =>
    this.id() === null ? undefined : `/thing/${String(this.id())}`,
  );
  readonly outdated = liveRefresh({
    resource: this.resource,
    params: () => this.id(),
    fetch: (id) => this.http.get<string>(`/thing/${String(id)}`),
    kinds: ['records'],
  });
}

describe('liveRefresh', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  async function setup() {
    const hub = new FakeHub();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: HUB_LINK, useValue: hub.create },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const settle = async (ms = 0) => {
      TestBed.tick();
      await vi.advanceTimersByTimeAsync(ms);
      TestBed.tick();
    };
    TestBed.inject(LiveUpdates).connect();
    http.expectOne('/api/v1/config').flush({ reconcileSeconds: 600 });
    await settle(500);
    const host = TestBed.createComponent(Host).componentInstance;
    await settle();
    const open = (url = '/thing/1') => http.match(url).filter((r) => !r.cancelled);
    const one = (url = '/thing/1') => {
      const found = open(url);
      expect(found).toHaveLength(1);
      return found[0];
    };
    const notice = async () => {
      hub.send('devicesChanged');
      await settle(250);
    };
    return { host, http, settle, open, one, notice };
  }

  async function loaded() {
    const context = await setup();
    context.one().flush('first');
    await context.settle();
    return context;
  }

  it('replaces the value without any loading state', async () => {
    const { host, one, notice, settle } = await loaded();

    await notice();
    expect(host.resource.isLoading()).toBe(false);
    one().flush('second');
    await settle();

    expect([host.resource.value(), host.outdated()]).toEqual(['second', false]);
  });

  it('keeps what is shown when it cannot be read, and says so until it can', async () => {
    const { host, one, notice, settle } = await loaded();

    await notice();
    one().flush('', { status: 500, statusText: 'Server Error' });
    await settle();
    expect([host.resource.value(), host.outdated()]).toEqual(['first', true]);

    await notice();
    one().flush('second');
    await settle();
    expect([host.resource.value(), host.outdated()]).toEqual(['second', false]);
  });

  it('asks once more for a change announced while it was asking, and only once', async () => {
    const { host, one, open, notice, settle } = await loaded();

    await notice();
    const first = one();
    await notice();
    await notice();
    expect(open()).toHaveLength(0); // nothing alongside the one out

    first.flush('second');
    await settle();
    one().flush('third');
    await settle();

    expect([host.resource.value(), open().length]).toEqual(['third', 0]);
  });

  it('never lets its answer replace one loaded or set since it asked', async () => {
    const { host, one, notice, settle } = await loaded();
    await notice();
    const stale = one();

    host.resource.set('saved by the page');
    await settle();
    stale.flush('older');
    await settle();

    expect(host.resource.value()).toBe('saved by the page');
    one().flush('read again');
    await settle();
    expect(host.resource.value()).toBe('read again');
  });

  it('waits for a load that is under way and then follows it', async () => {
    const { host, one, open, notice, settle } = await loaded();
    host.resource.reload();
    await settle();
    const loading = one();

    await notice();
    expect(open()).toHaveLength(0);
    loading.flush('reloaded');
    await settle();

    one().flush('newer');
    await settle();
    expect(host.resource.value()).toBe('newer');
  });

  it('abandons what it was reading when the page moves to another record', async () => {
    const { host, one, notice, settle } = await loaded();
    await notice();
    const stale = one();

    host.id.set(2);
    await settle();
    one('/thing/2').flush('the other');
    await settle();

    expect(stale.cancelled).toBe(true);
    expect(host.resource.value()).toBe('the other');
  });
});
