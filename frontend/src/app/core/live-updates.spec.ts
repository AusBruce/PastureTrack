import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { FakeHub } from '../testing/fake-hub';
import { HUB_LINK, retryDelay } from './hub-link';
import { LiveKind, LiveUpdates } from './live-updates';

describe('LiveUpdates', () => {
  let visibility: DocumentVisibilityState;

  beforeEach(() => {
    vi.useFakeTimers();
    visibility = 'visible';
    vi.spyOn(document, 'visibilityState', 'get').mockImplementation(() => visibility);
    // The middle of the jitter, so that the delays are exact.
    vi.spyOn(Math, 'random').mockReturnValue(1);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  function setup(hub = new FakeHub()) {
    const create = vi.fn(hub.create);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: HUB_LINK, useValue: create },
      ],
    });
    const live = TestBed.inject(LiveUpdates);
    const http = TestBed.inject(HttpTestingController);
    const wait = (ms = 0) => vi.advanceTimersByTimeAsync(ms);
    const connect = async (reconcileSeconds = 30) => {
      live.connect();
      http.expectOne('/api/v1/config').flush({ tiles: null, refreshSeconds: 10, reconcileSeconds });
      await wait();
    };
    const count = (...kinds: LiveKind[]) => {
      const seen = { times: 0 };
      live.changes(...kinds).subscribe(() => seen.times++);
      return seen;
    };
    const look = (state: DocumentVisibilityState) => {
      visibility = state;
      document.dispatchEvent(new Event('visibilitychange'));
    };
    return { live, hub, create, http, wait, connect, count, look };
  }

  it('connects once however often it is asked', async () => {
    const { live, hub, create, connect, wait } = setup();
    expect(live.state()).toBe('connecting');

    await connect();
    live.connect();
    await wait();

    expect(live.state()).toBe('connected');
    expect([create.mock.calls.length, hub.starts]).toEqual([1, 1]);
  });

  it('keeps trying after a first connection that fails, waiting longer each time', async () => {
    const hub = new FakeHub();
    hub.failures = 2;
    const { live, connect, wait } = setup(hub);

    await connect();
    expect([live.state(), hub.starts]).toEqual(['disconnected', 1]);

    await wait(999);
    expect(hub.starts).toBe(1);
    await wait(1);
    expect([live.state(), hub.starts]).toEqual(['disconnected', 2]);
    await wait(1999);
    expect(hub.starts).toBe(2);
    await wait(1);
    expect([live.state(), hub.starts]).toEqual(['connected', 3]);
  });

  it('spreads and caps the delays between attempts', () => {
    expect([retryDelay(0, () => 0), retryDelay(0, () => 1)]).toEqual([500, 1000]);
    expect([retryDelay(3, () => 1), retryDelay(5, () => 1), retryDelay(60, () => 1)]).toEqual([
      8000, 30_000, 30_000,
    ]);
  });

  it('shows an interruption, then reads again once restored', async () => {
    const { live, hub, connect, wait, count } = setup();
    const seen = count('alerts');
    await connect();
    await wait(250);
    seen.times = 0;

    hub.drop();
    expect(live.state()).toBe('reconnecting');
    hub.restore();
    await wait(250);

    expect([live.state(), seen.times]).toEqual(['connected', 1]);
  });

  it('starts again after the connection closes for good', async () => {
    const { live, hub, connect, wait } = setup();
    await connect();

    hub.close();
    expect(live.state()).toBe('disconnected');
    await wait(1000);

    expect([live.state(), hub.starts]).toEqual(['connected', 2]);
  });

  it('tries at once when a disconnected page comes back into view', async () => {
    const hub = new FakeHub();
    hub.failures = 1;
    const { live, connect, wait, look } = setup(hub);
    await connect();

    look('hidden');
    look('visible');
    await wait();

    expect([live.state(), hub.starts]).toEqual(['connected', 2]);
    await wait(60_000);
    expect(hub.starts).toBe(2); // the pending attempt was dropped, not doubled
  });

  it('tells only those interested, once for a burst', async () => {
    const { hub, connect, wait, count } = setup();
    await connect();
    await wait(250);
    const alerts = count('alerts');
    const records = count('records');

    hub.send('alertsChanged');
    hub.send('alertsChanged');
    hub.send('alertsChanged', { version: 2 }); // a shape this version does not know
    await wait(250);

    expect([alerts.times, records.times]).toEqual([1, 0]);
  });

  it('reads again at the configured interval, whether or not it is connected', async () => {
    const hub = new FakeHub();
    hub.failures = 100;
    const { connect, wait, count } = setup(hub);
    const seen = count('alerts');
    await connect(45);

    await wait(45_000 + 250);
    await wait(45_000);

    expect(seen.times).toBe(2);
  });

  it('is quiet while the page is hidden and reads again on return', async () => {
    const { hub, connect, wait, count, look } = setup();
    await connect();
    await wait(250);
    const seen = count('alerts');

    look('hidden');
    hub.send('alertsChanged');
    await wait(90_000);
    expect(seen.times).toBe(0);

    look('visible');
    await wait(250);
    expect(seen.times).toBe(1);
  });

  it('passes announced positions on', async () => {
    const { live, hub, connect } = setup();
    await connect();
    const received: unknown[] = [];
    live.positions$.subscribe((message) => received.push(message.positions));

    hub.send('positionsChanged', { positions: [{ id: 7 }] });

    expect(received).toEqual([[{ id: 7 }]]);
  });

  it('stops the connection and its timers with the application', async () => {
    const { hub, connect, wait } = setup();
    await connect();

    TestBed.resetTestingModule();
    hub.close();
    await wait(60_000);

    expect([hub.stops, hub.starts]).toEqual([1, 1]);
  });
});
