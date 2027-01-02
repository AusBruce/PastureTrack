import { Component, type Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { MapPaddock, MapPosition, MapPositions } from '../../api/map-api';
import type { SimulatorState } from '../../api/simulator-api';
import { HUB_LINK } from '../../core/hub-link';
import { LiveUpdates } from '../../core/live-updates';
import { FakeHub } from '../../testing/fake-hub';
import { openForm } from '../../testing/form-harness';
import { MapPage } from './map-page';
import { MapViewMemory } from './map-view-memory';

const POSITIONS = '/api/v1/map/positions';
const CONFIG = '/api/v1/config';
const PADDOCKS = '/api/v1/map/paddocks';
const CAPABILITIES = '/api/v1/capabilities';
const SIMULATOR = '/api/v1/simulator';

const LONG_NAME = 'The long paddock beside the creek <img src=x onerror=alert(1)>';
const FIELDS: MapPaddock[] = [
  {
    id: 3,
    name: 'North Ridge',
    boundary: [
      { latitude: -36.7, longitude: 144.2 },
      { latitude: -36.7, longitude: 144.21 },
      { latitude: -36.71, longitude: 144.21 },
    ],
    assignedAnimals: 64,
  },
  { id: 4, name: LONG_NAME, boundary: null, assignedAnimals: 0 },
];

const animal = (id: number, changes: Partial<MapPosition> = {}): MapPosition => ({
  id,
  identifier: `LV-${id.toString().padStart(4, '0')}`,
  name: null,
  type: 'Cattle',
  latitude: -36.7 - id * 0.001,
  longitude: 144.2 + id * 0.001,
  recordedAt: '2027-01-15T03:00:00Z',
  isStale: false,
  collarStatus: 'Online',
  collarIdentifier: `COL-${(1000 + id).toString()}`,
  revision: 1,
  ...changes,
});

const map = (items: MapPosition[], withoutLocation = 0): MapPositions => ({
  dataSetId: 'demo',
  asOfRevision: 1,
  timeZone: 'Australia/Melbourne',
  generatedAt: '2027-01-15T03:00:30Z',
  freshnessMinutes: 5,
  activeAnimals: items.length + withoutLocation,
  withoutLocation,
  items,
});

const HERD = [
  animal(1, { name: 'Willow 1' }),
  animal(2, { isStale: true, collarStatus: 'Offline' }),
];

@Component({ template: '<p>Animal record</p>' })
class Record {}

async function setup(url = '/map', providers: Provider[] = []) {
  const page = await openForm(
    [
      { path: 'map', component: MapPage },
      { path: 'livestock/:id', component: Record },
    ],
    url,
    false,
    providers,
  );
  const markers = () => [...page.element().querySelectorAll<HTMLElement>('.pt-map-marker')];
  const positions = async (body: MapPositions = map(HERD), status = 200) => {
    await page.answer('GET', POSITIONS, body, status);
  };
  const advance = async (ms: number) => {
    await vi.advanceTimersByTimeAsync(ms);
    TestBed.tick();
  };
  const inList = (id: number) =>
    page.find(`app-animal-list button[data-animal="${id.toString()}"]`) as HTMLButtonElement;
  const areas = () => [...page.element().querySelectorAll<SVGPathElement>('path.pt-map-area')];
  const paddocks = async (body: MapPaddock[] = [], status = 200) => {
    await page.answer('GET', PADDOCKS, body, status);
  };
  const capabilities = async (simulatorControl = false) => {
    await page.answer('GET', CAPABILITIES, { simulatorControl });
  };
  return { ...page, markers, positions, paddocks, capabilities, areas, advance, inList };
}

/** The page once its settings and first positions have arrived. */
async function loaded(body?: MapPositions, url?: string, fields: MapPaddock[] = []) {
  const page = await setup(url);
  await page.paddocks(fields);
  await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10 });
  await page.positions(body);
  return page;
}

describe('MapPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('says it is loading, then plots each position and states how many have none', async () => {
    page = await setup();
    await page.paddocks();
    expect(page.page()).toContain('Loading the farm map');

    await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10 });
    await page.positions(map(HERD, 3));

    expect(page.markers()).toHaveLength(2);
    expect(page.text('.counts')).toEqual([
      '2 of 5 animals shown. 3 not shown: no known location. 1 with a stale location.',
    ]);
    // Stale is a different shape and says so, not only a different colour (AC-003.3).
    expect(page.markers().map((m) => m.title)).toEqual([
      'LV-0001, current location',
      'LV-0002, stale location',
    ]);
    expect(page.markers().map((m) => !!m.querySelector('path.pt-map-stale'))).toEqual([
      false,
      true,
    ]);
    // Hundreds of markers are not tab stops; the list is the keyboard route.
    expect(page.markers().every((m) => !m.hasAttribute('tabindex'))).toBe(true);
  });

  it('shows the identifier, the farm-local time and the link for a selected marker', async () => {
    page = await loaded();

    page.markers()[1].click();
    await page.settle();

    expect(page.url()).toBe('/map?animal=2');
    expect(page.text('.panel h2')).toEqual(['LV-0002']);
    expect(page.find('.panel').textContent).toContain('15 January 2027 at 2:00 pm AEDT');
    expect(page.find('.panel').textContent).toContain('Stale location.');
    expect(page.find('.panel a').getAttribute('href')).toBe('/livestock/2?via=map');
    expect(page.markers()[1].classList).toContain('is-selected');
    expect(page.markers()[0].classList).not.toContain('is-selected');
  });

  it('reaches the same details from the list, moving focus there and back', async () => {
    page = await loaded();

    page.inList(1).focus();
    page.inList(1).click();
    await page.settle();
    expect(page.focused()).toBe(page.find('.panel h2'));
    expect(page.find('.panel').textContent).toContain('Willow 1');
    expect(page.inList(1).getAttribute('aria-pressed')).toBe('true');

    page
      .find('.panel h2')
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await page.settle();

    expect(page.url()).toBe('/map');
    expect(page.element().querySelector('.panel')).toBeNull();
    expect(page.focused()).toBe(page.inList(1));
  });

  it('searches the list and narrows it to stale locations', async () => {
    page = await loaded();

    const search = page.find('app-animal-list input[type="search"]') as HTMLInputElement;
    search.value = 'willow';
    search.dispatchEvent(new Event('input'));
    await page.advance(250);
    expect(page.text('app-animal-list .who strong')).toEqual(['LV-0001']);

    search.value = '';
    search.dispatchEvent(new Event('input'));
    await page.advance(250);
    page.find('app-animal-list input[type="checkbox"]').click();
    await page.settle();
    expect(page.text('app-animal-list .who strong')).toEqual(['LV-0002']);
    expect(page.text('app-animal-list .count')).toEqual(['1 animal listed']);
  });

  it('asks again every interval, one request at a time, and moves only what changed', async () => {
    page = await loaded(map(HERD), '/map?animal=1');
    const [first, second] = page.markers();

    await page.advance(9_000);
    expect(page.open('GET', POSITIONS)).toHaveLength(0);
    await page.advance(1_000);
    const request = page.one('GET', POSITIONS);
    // Still out when the next tick comes: nothing is sent behind it.
    await page.advance(30_000);
    await page.click('Refresh');
    expect(page.open('GET', POSITIONS)).toHaveLength(0);

    request.flush(map([animal(1, { latitude: -36.9, isStale: true }), animal(3)]));
    await page.settle();

    // LV-0002 has gone, LV-0003 is new, and LV-0001 changed its look, not its selection.
    expect(page.markers().map((m) => m.title)).toEqual([
      'LV-0001, stale location',
      'LV-0003, current location',
    ]);
    expect(first.isConnected).toBe(true);
    expect(second.isConnected).toBe(false);
    expect(page.url()).toBe('/map?animal=1');
    expect(page.find('.panel').textContent).toContain('-36.900000');
  });

  it('reads again after a request under way when an announcement names an unknown animal', async () => {
    const hub = new FakeHub();
    page = await setup('/map', [{ provide: HUB_LINK, useValue: hub.create }]);
    await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10 });
    await page.positions();
    await page.paddocks();
    await page.capabilities();
    TestBed.inject(LiveUpdates).connect();
    await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10, reconcileSeconds: 600 });
    // The read that connecting asks for.
    await page.advance(300);
    await page.positions();
    await page.paddocks();
    await page.advance(9700);
    const outstanding = page.http.match(POSITIONS);
    expect(outstanding).toHaveLength(1);

    hub.send('positionsChanged', { dataSetId: 'demo', positions: [animal(9)] });
    await page.advance(0);
    outstanding[0].flush(map(HERD));
    await page.advance(0);

    await page.positions(map([...HERD, animal(9)]));
    expect(page.markers()).toHaveLength(3);
  });

  it('keeps what it had when a refresh fails, says it may be out of date, and recovers', async () => {
    page = await loaded();

    await page.click('Refresh');
    await page.paddocks();
    await page.positions(map([]), 500);

    expect(page.markers()).toHaveLength(2);
    expect(page.page()).toContain('may be out of date');

    await page.advance(10_000);
    await page.positions();
    expect(page.page()).not.toContain('may be out of date');
  });

  it('offers a retry when the first request fails', async () => {
    page = await setup();
    await page.paddocks();
    await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10 });
    await page.positions(map([]), 503);

    expect(page.page()).toContain('The farm map could not be loaded');
    await page.click('Retry');
    await page.paddocks();
    await page.positions();

    expect(page.markers()).toHaveLength(2);
  });

  it('still shows positions when the settings cannot be read', async () => {
    page = await setup();
    await page.paddocks();
    await page.answer('GET', CONFIG, {}, 500);
    await page.positions();

    expect(page.markers()).toHaveLength(2);
  });

  it('stops asking while the tab is hidden and once it is left', async () => {
    page = await loaded();
    const visibility = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');

    await page.advance(60_000);
    expect(page.open('GET', POSITIONS)).toHaveLength(0);

    visibility.mockReturnValue('visible');
    document.dispatchEvent(new Event('visibilitychange'));
    await page.settle();
    await page.positions();
    visibility.mockRestore();

    await page.go('/livestock/1');
    await page.advance(60_000);
    expect(page.open('GET', POSITIONS)).toHaveLength(0);
    expect(document.querySelectorAll('.pt-map-marker')).toHaveLength(0);
  });

  it('says so when a selected animal is no longer plotted', async () => {
    page = await loaded(map(HERD), '/map?animal=99');

    expect(page.text('.panel h2')).toEqual(['Animal not on the map']);
    expect(page.find('.panel a').getAttribute('href')).toBe('/livestock/99?via=map');
  });

  it('draws each boundary with its name as text, and selects it with its assigned count', async () => {
    page = await loaded(undefined, undefined, FIELDS);

    // The paddock without a usable boundary is listed, not drawn.
    expect(page.areas()).toHaveLength(1);
    expect(page.text('.leaflet-tooltip')).toEqual(['North Ridge']);
    expect(page.text('.paddocks .name')).toEqual(['North Ridge', LONG_NAME]);
    expect(page.element().querySelector('.paddocks img')).toBeNull();

    page.areas()[0].dispatchEvent(new MouseEvent('click', { bubbles: true }));
    await page.settle();

    expect(page.url()).toBe('/map?paddock=3');
    expect(page.text('.panel h2')).toEqual(['North Ridge']);
    expect(page.find('.panel dl').textContent).toContain('64');
    expect(page.find('.panel a').getAttribute('href')).toBe('/livestock?paddockId=3');
    expect(page.areas()[0].classList).toContain('is-selected');
  });

  it('selects a paddock from the list, and returns focus there on closing', async () => {
    page = await loaded(undefined, '/map?animal=1', FIELDS);
    const entry = page.find('.paddocks button[data-paddock="4"]');

    entry.click();
    await page.settle();
    expect(page.url()).toBe('/map?paddock=4');
    expect(page.focused()).toBe(page.find('.panel h2'));
    expect(page.find('.panel').textContent).toContain('Unavailable');

    await page.click('Close');
    expect(page.url()).toBe('/map');
    expect(page.focused()).toBe(entry);
  });

  it('hides the boundaries on request and says when none are defined', async () => {
    page = await loaded(undefined, undefined, FIELDS);
    const toggle = page.element().querySelectorAll<HTMLInputElement>('.controls input')[1];

    toggle.click();
    await page.settle();
    expect(page.areas()).toHaveLength(0);
    expect(page.markers()).toHaveLength(2);

    await page.click('Refresh');
    await page.paddocks([]);
    await page.positions();
    expect(page.page()).toContain('No paddocks are defined');
  });

  it('keeps the animals when the boundaries cannot be loaded, and retries them', async () => {
    page = await setup();
    await page.paddocks([], 500);
    await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10 });
    await page.positions();
    expect(page.markers()).toHaveLength(2);
    expect(page.page()).toContain('Paddock boundaries could not be loaded');

    await page.click('Retry paddocks');
    await page.paddocks(FIELDS);
    expect(page.areas()).toHaveLength(1);
  });

  it('offers no simulator controls where the server does not accept them', async () => {
    page = await loaded();
    await page.capabilities(false);

    expect(page.element().querySelector('app-simulator-panel')).toBeNull();
    expect(page.open('GET', SIMULATOR)).toHaveLength(0);
  });

  describe('simulator controls', () => {
    const state = (changes: Partial<SimulatorState> = {}): SimulatorState => ({
      running: false,
      intervalSeconds: 30,
      minIntervalSeconds: 5,
      maxIntervalSeconds: 600,
      startedAt: null,
      lastCycleAt: null,
      lastCycleFailed: false,
      acceptedReadings: 0,
      refusedReadings: 0,
      scenarios: [],
      timeZone: 'Australia/Melbourne',
      ...changes,
    });
    const running = state({
      running: true,
      startedAt: '2027-01-15T03:00:00Z',
      acceptedReadings: 12,
    });

    async function panel(url?: string, first = state()) {
      const ready = await loaded(undefined, url);
      await ready.capabilities(true);
      await ready.answer('GET', SIMULATOR, first);
      return ready;
    }

    it('starts once however often it is pressed, then reads positions again', async () => {
      page = await panel();
      expect(page.find('app-simulator-panel .status').textContent).toContain('Stopped');

      await page.click('Start');
      await page.click('Start');
      await page.answer('POST', `${SIMULATOR}/start`, running);

      expect(page.find('app-simulator-panel').textContent).toContain('12 readings stored');
      await page.positions({ ...map(HERD), generatedAt: '2027-01-15T03:00:05Z' });
      await page.answer('GET', SIMULATOR, running);

      await page.click('Stop');
      await page.click('Stop');
      await page.answer('POST', `${SIMULATOR}/stop`, state());
      expect(page.find('app-simulator-panel .status').textContent).toContain('Stopped');
    });

    it('sends nothing for an interval out of range', async () => {
      page = await panel();
      const input = page.find('#simulator-interval') as HTMLInputElement;

      for (const value of ['4', '5.5', '601', '']) {
        input.value = value;
        input.dispatchEvent(new Event('input'));
        await page.click('Start');
        expect(page.open('POST', `${SIMULATOR}/start`), value).toHaveLength(0);
        expect(input.getAttribute('aria-invalid'), value).toBe('true');
      }
    });

    it('applies a scenario to the selected collar and shows offline as pending', async () => {
      page = await panel('/map?animal=1');

      await page.click('Stop reporting');
      const request = page.one('POST', `${SIMULATOR}/scenarios`);
      expect(request.request.body).toEqual({ deviceIdentifier: 'COL-1001', scenario: 'Offline' });
      request.flush(
        state({
          scenarios: [
            {
              deviceIdentifier: 'COL-1001',
              scenario: 'Offline',
              offlineAt: '2027-01-15T03:15:00Z',
              isPending: true,
            },
          ],
        }),
      );
      await page.settle();

      expect(page.find('app-simulator-panel .scenarios').textContent).toContain(
        'pending: counts as offline after',
      );
      expect(page.find('.scenarios button').getAttribute('aria-label')).toBe('Restore COL-1001');
    });

    it('does not resend after a lost answer, but reads the state again', async () => {
      page = await panel();

      await page.click('Start');
      await page.lose('POST', `${SIMULATOR}/start`);

      expect(page.find('app-simulator-panel [role="alert"]').textContent).toContain(
        'may or may not have happened',
      );
      expect(page.open('POST', `${SIMULATOR}/start`)).toHaveLength(0);
      await page.answer('GET', SIMULATOR, running);
      expect(page.find('app-simulator-panel .status').textContent).toContain('Running');
    });

    it('ignores a state read that a command has overtaken', async () => {
      page = await panel();
      await page.advance(10_000);
      await page.positions({ ...map(HERD), generatedAt: '2027-01-15T03:00:10Z' });
      const stale = page.one('GET', SIMULATOR);

      await page.click('Start');
      await page.answer('POST', `${SIMULATOR}/start`, running);
      stale.flush(state());
      await page.settle();

      expect(page.find('app-simulator-panel .status').textContent).toContain('Running');
    });
  });

  it('comes back to the view it was left at, without moving to the selection again', async () => {
    page = await loaded();
    page.inList(1).click();
    await page.settle();
    const memory = TestBed.inject(MapViewMemory);
    const left = { latitude: -30, longitude: 140, zoom: 6 };
    memory.view = left;

    await page.go('/livestock/1');
    await page.go('/map?animal=1');
    await page.paddocks();
    await page.answer('GET', CONFIG, { tiles: null, refreshSeconds: 10 });
    await page.positions();

    // A pan would have reported a different view.
    expect(memory.view).toEqual(left);
  });

  it('remembers whether animals are shown and where the map was', async () => {
    page = await loaded();

    page.find('.controls input[type="checkbox"]').click();
    await page.settle();

    expect(page.markers()).toHaveLength(0);
    expect(TestBed.inject(MapViewMemory).showAnimals).toBe(false);
  });
});
