import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
  TestRequest,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { LivestockDetail } from '../../api/livestock-api';
import { appConfig } from '../../app.config';
import { provideFakeBreakpoints } from '../../testing/fake-breakpoints';
import { LivestockDetailPage } from './livestock-detail-page';
import { LivestockPage } from './livestock-page';

const animal = (changes: Partial<LivestockDetail> = {}): LivestockDetail => ({
  id: 1,
  identifier: 'LV-0001',
  name: 'Willow 1',
  type: 'Cattle',
  archivedAt: null,
  version: 0,
  timeZone: 'Australia/Melbourne',
  paddock: { id: 3, name: 'North Ridge', assignmentId: 31 },
  collar: {
    id: 7,
    identifier: 'COL-1001',
    status: 'Online',
    batteryPercent: 78,
    lastReceivedAt: '2027-01-15T03:00:00Z',
    assignmentId: 31,
    label: null,
  },
  lastLocation: {
    latitude: -37.1234564,
    longitude: 145.5,
    recordedAt: '2027-01-15T02:59:00Z',
    isStale: false,
  },
  activeAlerts: [
    { id: 2, type: 'BoundaryBreach', raisedAt: '2027-01-15T02:00:00Z', acknowledgedAt: null },
    {
      id: 1,
      type: 'BoundaryBreach',
      raisedAt: '2027-01-14T02:00:00Z',
      acknowledgedAt: '2027-01-14T03:00:00Z',
    },
  ],
  ...changes,
});

const BARE = animal({
  id: 2,
  identifier: 'LV-0002',
  name: null,
  paddock: null,
  collar: null,
  lastLocation: null,
  activeAlerts: [],
});

const LIST_QUERY =
  'search=LV&paddockId=3&type=Cattle&collarStatus=Online&alertState=Active&sort=-name&page=2&pageSize=10';

async function setup(url = '/livestock/1', { mobile = false } = {}) {
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      provideRouter([
        { path: 'livestock', component: LivestockPage },
        { path: 'livestock/:id', component: LivestockDetailPage },
      ]),
      provideFakeBreakpoints(mobile).provider,
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  const harness = await RouterTestingHarness.create();
  const router = TestBed.inject(Router);
  const http = TestBed.inject(HttpTestingController);
  router.setUpLocationChangeListener();
  await router.navigateByUrl(url);
  const root = harness.fixture.nativeElement as HTMLElement;

  const settle = async () => {
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
  };
  await settle();
  const element = (): HTMLElement => {
    const rendered = harness.routeNativeElement;
    if (!rendered) {
      throw new Error('Nothing is rendered');
    }
    return rendered;
  };
  const requests = () => http.match((r) => r.url.startsWith('/api/v1/livestock/'));
  const request = (): TestRequest => {
    const open = requests().filter((r) => !r.cancelled);
    expect(open).toHaveLength(1);
    return open[0];
  };
  const respond = async (body = animal()) => {
    request().flush(body);
    await settle();
  };
  const fail = async (status: number) => {
    if (status === 0) {
      request().error(new ProgressEvent('error'));
    } else {
      request().flush({ title: 'secret detail' }, { status, statusText: 'x' });
    }
    await settle();
  };
  const text = (selector = 'h1') =>
    [...element().querySelectorAll(selector)].map((node) =>
      node.textContent.replace(/\s+/g, ' ').trim(),
    );
  const page = () => element().textContent.replace(/\s+/g, ' ');
  const go = async (to: string) => {
    await router.navigateByUrl(to);
    await settle();
  };
  const button = (label: string) =>
    [...element().querySelectorAll('button')].find((b) => b.textContent.trim().startsWith(label));
  const link = (label: string) =>
    [...element().querySelectorAll('a')].find((a) => a.textContent.includes(label));

  return {
    root,
    router,
    http,
    element,
    settle,
    requests,
    request,
    respond,
    fail,
    text,
    page,
    go,
    button,
    link,
  };
}

describe('LivestockDetailPage', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('asks once for the animal in the address and announces that it is loading', async () => {
    const { request, text, element } = await setup('/livestock/42');

    expect(request().request.url).toBe('/api/v1/livestock/42');
    expect(text('[role="status"]')).toEqual(['Loading animal details.']);
    expect(element().querySelector('section')).toBeNull();
  });

  it('AC-005.2: shows the record, assignments, location and alerts in farm time', async () => {
    const { respond, text, page } = await setup();

    await respond();

    expect(text()).toEqual(['LV-0001']);
    expect(text('app-page-header p')).toEqual(['Willow 1 · Cattle']);
    expect(text('h2')).toEqual([
      'Animal information',
      'Collar',
      'Last known location',
      'Active alerts',
    ]);
    expect(text('dd')).toEqual([
      'LV-0001',
      'Willow 1',
      'Cattle',
      'North Ridge',
      'COL-1001',
      'Online',
      '78%',
      '15 January 2027 at 2:00 pm AEDT',
      '-37.123456',
      '145.500000',
      '15 January 2027 at 1:59 pm AEDT',
      '15 January 2027 at 1:00 pm AEDT',
      'Not acknowledged',
      '14 January 2027 at 1:00 pm AEDT',
      'Acknowledged 14 January 2027 at 2:00 pm AEDT',
    ]);
    expect(text('h3')).toEqual(['Boundary breach', 'Boundary breach']);
    expect(page()).toContain('Collar status: Online');
    expect(page()).not.toContain('Stale location');
    expect(page()).not.toContain('T03:00:00Z');
  });

  it('AC-005.3: says what is unavailable instead of leaving it blank', async () => {
    const { respond, page, text } = await setup('/livestock/2');

    await respond(BARE);

    expect(text('app-page-header p')).toEqual(['Name unavailable · Cattle']);
    for (const missing of [
      'Name unavailable',
      'No paddock assigned',
      'No collar assigned',
      'Location unavailable',
      'No active alerts',
    ]) {
      expect(page()).toContain(missing);
    }
  });

  it('shows a collar that has not reported, without inventing a battery level', async () => {
    const { respond, page } = await setup();

    await respond(
      animal({
        collar: {
          id: 7,
          identifier: 'COL-9',
          status: 'AwaitingFirstSignal',
          batteryPercent: null,
          lastReceivedAt: null,
          assignmentId: 31,
          label: null,
        },
      }),
    );

    expect(page()).toContain('Awaiting first signal');
    expect(page()).toContain('Battery unknown');
    expect(page()).toContain('No signal received yet');
    expect(page()).not.toContain('%');
  });

  it('shows an empty battery as zero, and marks a stale location in words', async () => {
    const { respond, page } = await setup();
    const full = animal();

    await respond(
      animal({
        collar: {
          id: 7,
          identifier: 'COL-1001',
          status: 'Offline',
          batteryPercent: 0,
          lastReceivedAt: '2027-01-15T01:00:00Z',
          assignmentId: 31,
          label: null,
        },
        lastLocation: full.lastLocation && { ...full.lastLocation, isStale: true },
      }),
    );

    expect(page()).toContain('Battery 0%');
    expect(page()).not.toContain('Battery unknown');
    expect(page()).toContain('Collar status: Offline');
    expect(page()).toContain('Stale location. The animal may no longer be here.');
  });

  it('says that an archived animal is archived', async () => {
    const { respond, page } = await setup();

    await respond(animal({ archivedAt: '2027-01-01T00:00:00Z' }));

    expect(page()).toContain('Archived on 1 January 2027');
  });

  it('AC-005.4: shows not found, with a way back to the list and no retry', async () => {
    const { fail, text, link, button, page } = await setup(`/livestock/99?${LIST_QUERY}`);

    await fail(404);

    expect(text()).toEqual(['Animal not found']);
    expect(link('Return to the livestock list')?.getAttribute('href')).toBe(
      `/livestock?${LIST_QUERY}`,
    );
    expect(button('Retry')).toBeUndefined();
    expect(page()).not.toContain('secret detail');
  });

  it.each(['abc', '0', '-3', '1.5', '99999999999999999999'])(
    'treats the address %s as not found, without asking the server',
    async (id) => {
      const { requests, text } = await setup(`/livestock/${id}`);

      expect(requests()).toHaveLength(0);
      expect(text()).toEqual(['Animal not found']);
    },
  );

  it.each([
    [0, 'could not be reached'],
    [502, 'could not be reached'],
    [500, 'could not load this animal'],
  ])('tells a %i failure apart and recovers on retry, keeping focus', async (status, message) => {
    const { root, fail, respond, button, settle, element, page } = await setup();
    document.body.append(root);

    await fail(status);
    expect(element().querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(page()).not.toContain('secret detail');
    expect(page()).not.toContain('Animal not found');

    const retry = button('Retry');
    retry?.focus();
    retry?.click();
    await settle();
    expect(button('Retrying…')).toBe(retry);
    expect(document.activeElement).toBe(retry);

    await respond();

    expect(element().querySelector('[role="alert"]')).toBeNull();
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Animal details');
    root.remove();
  });

  it('loads the new animal when the key changes, never showing the previous one', async () => {
    const { respond, go, page, request, text } = await setup();
    await respond();

    await go('/livestock/2');

    expect(page()).not.toContain('LV-0001');
    expect(page()).toContain('Loading animal details');
    expect(request().request.url).toBe('/api/v1/livestock/2');
    expect(text()).toEqual(['Livestock detail']);
  });

  it('cancels the request for an animal that is no longer wanted', async () => {
    const { requests, go, respond, text } = await setup();
    const [first] = requests();

    await go('/livestock/2');

    expect(first.cancelled).toBe(true);
    await respond(BARE);
    expect(text()).toEqual(['LV-0002']);
  });

  it('drops one animal’s failure when another is chosen', async () => {
    const { fail, go, page } = await setup();
    await fail(500);

    await go('/livestock/2');

    expect(page()).toContain('Loading animal details');
    expect(page()).not.toContain('could not load');
  });

  it('keeps the list query on the way back, even when opened directly', async () => {
    const { respond, link, go } = await setup(`/livestock/1?${LIST_QUERY}`);
    await respond();
    expect(link('Back to livestock')?.getAttribute('href')).toBe(`/livestock?${LIST_QUERY}`);

    await go('/livestock/1');
    expect(link('Back to livestock')?.getAttribute('href')).toBe('/livestock');
  });

  it('carries nothing back that the list does not understand', async () => {
    const { respond, link } = await setup(
      '/livestock/1?returnUrl=https%3A%2F%2Fexample.com&type=Goat&page=3',
    );

    await respond();

    expect(link('Back to livestock')?.getAttribute('href')).toBe('/livestock?page=3');
  });

  it('opens an animal from the list and returns to the same query, by link or Back', async () => {
    for (const mobile of [false, true]) {
      TestBed.resetTestingModule();
      const { router, http, element, settle, respond, link } = await setup(
        `/livestock?${LIST_QUERY}`,
        { mobile },
      );
      const list = () => {
        http.expectOne('/api/v1/paddocks').flush([{ id: 3, name: 'North Ridge' }]);
        http
          .expectOne((r) => r.url === '/api/v1/livestock')
          .flush({
            items: [
              {
                id: 1,
                identifier: 'LV-0001',
                name: 'Willow 1',
                type: 'Cattle',
                paddockId: 3,
                paddockName: 'North Ridge',
                collarIdentifier: 'COL-1001',
                collarStatus: 'Online',
                activeAlertCount: 1,
                paddockAssignmentId: null,
              },
            ],
            page: 2,
            pageSize: 10,
            totalCount: 11,
          });
      };
      list();
      await settle();
      const open = element().querySelector<HTMLAnchorElement>(mobile ? 'li a' : 'tbody a');
      expect(open?.textContent.trim()).toBe('LV-0001');
      expect(open?.getAttribute('href')).toBe(`/livestock/1?${LIST_QUERY}`);

      open?.click();
      await settle();
      await respond();
      expect(router.url).toBe(`/livestock/1?${LIST_QUERY}`);

      link('Back to livestock')?.click();
      await settle();
      expect(router.url).toBe(`/livestock?${LIST_QUERY}`);
      list();
      await settle();

      TestBed.inject(Location).back();
      await settle();
      expect(router.url).toBe(`/livestock/1?${LIST_QUERY}`);
      await respond();

      TestBed.inject(Location).forward();
      await settle();
      expect(router.url).toBe(`/livestock?${LIST_QUERY}`);
    }
  });

  describe('editing', () => {
    const answerCapabilities = async (
      { http, settle }: Awaited<ReturnType<typeof setup>>,
      livestockWrites: boolean,
    ) => {
      http.expectOne('/api/v1/capabilities').flush({ livestockWrites });
      await settle();
    };

    it('offers to edit, keeping the list query, once the server says it accepts changes', async () => {
      const page = await setup(`/livestock/1?${LIST_QUERY}`);
      await page.respond();
      expect(page.link('Edit animal')).toBeUndefined();

      await answerCapabilities(page, true);

      expect(page.link('Edit animal')?.getAttribute('href')).toBe(
        `/livestock/1/edit?${LIST_QUERY}`,
      );
    });

    it('offers nothing where the server refuses changes', async () => {
      const page = await setup();
      await page.respond();

      await answerCapabilities(page, false);

      expect(page.link('Edit animal')).toBeUndefined();
    });

    it('offers nothing for an archived animal', async () => {
      const page = await setup();
      await page.respond(animal({ archivedAt: '2027-01-01T00:00:00Z' }));

      await answerCapabilities(page, true);

      expect(page.link('Edit animal')).toBeUndefined();
    });
  });

  describe('moving between paddocks', () => {
    const answerCapabilities = async (
      { http, settle }: Awaited<ReturnType<typeof setup>>,
      paddockWrites: boolean,
    ) => {
      http.expectOne('/api/v1/capabilities').flush({ paddockWrites });
      await settle();
    };

    it('AC-009.2: offers to change the paddock, carrying the animal and the list query', async () => {
      const page = await setup(`/livestock/1?${LIST_QUERY}`);
      await page.respond();

      await answerCapabilities(page, true);

      expect(page.link('Change paddock')?.getAttribute('href')).toBe(
        `/paddocks/assign?${LIST_QUERY}&animal=1`,
      );
    });

    it('offers to assign one to an animal that has none', async () => {
      const page = await setup();
      await page.respond(animal({ paddock: null }));

      await answerCapabilities(page, true);

      expect(page.link('Assign a paddock')).toBeDefined();
    });

    it.each([
      ['a read-only server', {}, false],
      ['an archived animal', { archivedAt: '2027-01-01T00:00:00Z' }, true],
    ])('offers nothing for %s', async (_, changes, writes) => {
      const page = await setup();
      await page.respond(animal(changes));

      await answerCapabilities(page, writes);

      expect(page.link('Change paddock')).toBeUndefined();
    });
  });
});
