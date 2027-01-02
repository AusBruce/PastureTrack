import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { FakeHub } from '../testing/fake-hub';
import { HUB_LINK, retryDelay } from './hub-link';
import { HIDDEN_RELEASE_MS, LiveKind, LiveUpdates } from './live-updates';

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

  /** As the real client does, closing is announced while the connection is still stopping. */
  function closingOnStop(hub: FakeHub): () => void {
    let finish: () => void = () => undefined;
    vi.spyOn(hub, 'stop').mockImplementation(() => {
      hub.stops++;
      return new Promise<void>((resolve) => {
        finish = () => {
          hub.close();
          resolve();
        };
      });
    });
    return () => {
      finish();
    };
  }

  it('lets the connection go after five minutes out of view, and no sooner', async () => {
    const { live, hub, connect, wait, look } = setup();
    const closed = closingOnStop(hub);
    await connect();

    look('hidden');
    await wait(HIDDEN_RELEASE_MS - 1);
    expect([live.state(), hub.stops]).toEqual(['connected', 0]);
    await wait(1);
    closed();
    await wait(60 * 60_000);

    expect([live.state(), hub.stops, hub.starts]).toEqual(['disconnected', 1, 1]);
  });

  it('connects and reads again when a released page comes back', async () => {
    const { live, hub, connect, wait, count, look } = setup();
    await connect();
    await wait(250);
    const seen = count('alerts');
    look('hidden');
    await wait(HIDDEN_RELEASE_MS);
    seen.times = 0;

    look('visible');
    expect(live.state()).toBe('connecting');
    await wait(250);

    expect([live.state(), hub.starts, seen.times]).toEqual(['connected', 2, 1]);
  });

  it('keeps the connection of a page looked at again in time', async () => {
    const { live, hub, connect, wait, look } = setup();
    await connect();

    look('hidden');
    await wait(HIDDEN_RELEASE_MS - 1);
    look('visible');
    look('hidden');
    await wait(HIDDEN_RELEASE_MS - 1);

    expect([live.state(), hub.stops, hub.starts]).toEqual(['connected', 0, 1]);
  });

  it('stops retrying once a hidden page has been released', async () => {
    const hub = new FakeHub();
    hub.failures = 1000;
    const { live, connect, wait, look } = setup(hub);
    await connect();

    look('hidden');
    await wait(HIDDEN_RELEASE_MS);
    const attempts = hub.starts;
    hub.close(); // a late notice of closure
    await wait(60 * 60_000);

    expect([live.state(), hub.starts]).toEqual(['disconnected', attempts]);
  });

  it('releases a page that was opened out of view', async () => {
    visibility = 'hidden';
    const { live, hub, connect, wait } = setup();
    await connect();

    await wait(HIDDEN_RELEASE_MS);

    expect([live.state(), hub.stops]).toEqual(['disconnected', 1]);
  });

  it('waits for the connection to finish stopping before starting it again', async () => {
    const { live, hub, connect, wait, look } = setup();
    const closed = closingOnStop(hub);
    await connect();
    look('hidden');
    await wait(HIDDEN_RELEASE_MS);

    look('visible');
    await wait();
    expect([live.state(), hub.starts]).toEqual(['connecting', 1]);
    closed();
    await wait(60_000);

    expect([live.state(), hub.starts]).toEqual(['connected', 2]);
  });

  it.each(['succeeds', 'fails'])(
    'discards an attempt that %s after the page was released',
    async (outcome) => {
      const { live, hub, connect, wait, look } = setup();
      let settle: () => void = () => undefined;
      vi.spyOn(hub, 'start').mockImplementationOnce(() => {
        hub.starts++;
        return new Promise<void>((resolve, reject) => {
          settle = () => {
            if (outcome === 'succeeds') {
              resolve();
            } else {
              reject(new Error('stopped'));
            }
          };
        });
      });
      await connect();

      look('hidden');
      await wait(HIDDEN_RELEASE_MS);
      settle();
      await wait(60_000);
      expect([live.state(), hub.starts]).toEqual(['disconnected', 1]);

      look('visible');
      await wait();
      expect([live.state(), hub.starts]).toEqual(['connected', 2]);
    },
  );

  it('connects afresh when the page returns while a released attempt is still under way', async () => {
    const { live, hub, connect, wait, look } = setup();
    let fail: () => void = () => undefined;
    vi.spyOn(hub, 'start').mockImplementationOnce(() => {
      hub.starts++;
      return new Promise<void>((_, reject) => {
        fail = () => {
          reject(new Error('stopped'));
        };
      });
    });
    await connect();
    look('hidden');
    await wait(HIDDEN_RELEASE_MS);

    look('visible');
    fail();
    await wait();

    expect([live.state(), hub.starts]).toEqual(['connected', 2]);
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
