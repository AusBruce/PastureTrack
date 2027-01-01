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
import { DeviceList, DeviceListItem } from '../../api/devices-api';
import { appConfig } from '../../app.config';
import { provideFakeBreakpoints } from '../../testing/fake-breakpoints';
import { DevicesPage } from './devices-page';

const device = (changes: Partial<DeviceListItem> = {}): DeviceListItem => ({
  id: 1,
  identifier: 'COL-1001',
  label: null,
  livestock: { id: 4, identifier: 'LV-0001', name: 'Willow 1' },
  batteryPercent: 82,
  isLowBattery: false,
  connectivity: 'Online',
  lastReceivedAt: '2027-01-15T03:00:00Z',
  ...changes,
});

const ITEMS = [
  device(),
  device({
    id: 2,
    identifier: 'COL-1002',
    livestock: null,
    batteryPercent: 0,
    isLowBattery: true,
    connectivity: 'Offline',
  }),
  device({
    id: 3,
    identifier: 'COL-1003',
    batteryPercent: null,
    connectivity: 'AwaitingFirstSignal',
    lastReceivedAt: null,
  }),
  device({
    id: 4,
    identifier: 'COL-1004',
    batteryPercent: null,
    connectivity: 'Offline',
    lastReceivedAt: null,
  }),
];

const answer = (items = ITEMS, totalCount = 510, page = 1): DeviceList => ({
  items,
  page,
  pageSize: 25,
  totalCount,
  timeZone: 'Australia/Melbourne',
});

async function setup(url = '/devices', { mobile = false } = {}) {
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      provideRouter([{ path: 'devices', component: DevicesPage }]),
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
  TestBed.tick();

  const element = (): HTMLElement => {
    const rendered = harness.routeNativeElement;
    if (!rendered) {
      throw new Error('Nothing is rendered');
    }
    return rendered;
  };
  const settle = async () => {
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
  };
  const requests = () => http.match((r) => r.url === '/api/v1/devices');
  const request = (): TestRequest => {
    const open = requests().filter((r) => !r.cancelled);
    expect(open).toHaveLength(1);
    return open[0];
  };
  const respond = async (body = answer()) => {
    request().flush(body);
    await settle();
  };
  const text = (selector: string) =>
    [...element().querySelectorAll(selector)].map((node) =>
      node.textContent.replace(/\s+/g, ' ').trim(),
    );
  const status = () => text('[role="status"]')[0];
  const rows = () =>
    [...element().querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('th, td')].map((cell) =>
        cell.textContent.replace(/\s+/g, ' ').trim(),
      ),
    );
  const button = (label: string) =>
    [...element().querySelectorAll('button')].find((b) => b.textContent.trim().startsWith(label));

  return {
    harness,
    router,
    http,
    element,
    settle,
    requests,
    request,
    respond,
    text,
    status,
    rows,
    button,
  };
}

describe('DevicesPage', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('asks once for the first page and announces that it is loading', async () => {
    const { request, status, element } = await setup();

    expect(request().request.params.toString()).toBe('page=1&pageSize=25');
    expect(status()).toBe('Loading devices…');
    expect(element().querySelector('table')).toBeNull();
  });

  it('AC-007.1 to 007.3: shows each collar, saying what is missing', async () => {
    const { respond, status, rows, text } = await setup();

    await respond();

    expect(status()).toBe('510 collars');
    expect(text('thead th')).toEqual([
      'Device ID',
      'Assigned animal',
      'Battery level',
      'Connectivity',
      'Last telemetry',
    ]);
    const time = '15 January 2027 at 2:00 pm AEDT';
    expect(rows()).toEqual([
      ['COL-1001', 'LV-0001', '82%', 'Online', time],
      ['COL-1002', 'Unassigned', '0% Low', 'Offline', time],
      ['COL-1003', 'LV-0001', 'Battery unknown', 'Awaiting first signal', 'Never received'],
      ['COL-1004', 'LV-0001', 'Battery unknown', 'Offline', 'Never received'],
    ]);
  });

  it.each([false, true])(
    'shows a label under the ID only where there is one (cards: %s)',
    async (mobile) => {
      const { respond, text } = await setup('/devices', { mobile });

      await respond(answer([device({ label: 'Red strap' }), device({ id: 2 })]));

      expect(text('.label')).toEqual(['Red strap']);
    },
  );

  describe('registering', () => {
    const link = (element: HTMLElement) =>
      [...element.querySelectorAll('a')].find((a) => a.textContent.includes('Register device'));

    it('is offered, keeping the list page, once the server says it accepts changes', async () => {
      const { http, element, settle } = await setup('/devices?page=2&pageSize=10');
      expect(link(element())).toBeUndefined();

      http.expectOne('/api/v1/capabilities').flush({ deviceWrites: true });
      await settle();

      expect(link(element())?.getAttribute('href')).toBe('/devices/new?page=2&pageSize=10');
    });

    it.each([{ deviceWrites: false }, { livestockWrites: true }])(
      'is not offered on %o',
      async (capabilities) => {
        const { http, element, settle } = await setup();

        http.expectOne('/api/v1/capabilities').flush(capabilities);
        await settle();

        expect(link(element())).toBeUndefined();
      },
    );

    it('is not offered, and the list still shows, when that cannot be asked', async () => {
      const { http, element, settle, respond, rows } = await setup();

      http.expectOne('/api/v1/capabilities').error(new ProgressEvent('error'));
      await settle();
      await respond();

      expect(link(element())).toBeUndefined();
      expect(rows()).toHaveLength(4);
    });
  });

  it('keeps the battery bar out of the accessible text', async () => {
    const { respond, element } = await setup();

    await respond();

    const bars = element().querySelectorAll('app-battery-level .bar');
    expect(bars).toHaveLength(2);
    expect([...bars].every((bar) => bar.getAttribute('aria-hidden') === 'true')).toBe(true);
  });

  it('links to the collar with the list page, and to the animal without it', async () => {
    const { respond, element } = await setup('/devices?page=2&pageSize=10');

    await respond(answer(ITEMS, 30, 2));

    const links = [...element().querySelectorAll('tbody tr:first-child a')];
    expect(links.map((a) => a.getAttribute('href'))).toEqual([
      '/devices/1?page=2&pageSize=10',
      '/livestock/4',
    ]);
  });

  it('shows cards in place of the table on a narrow screen', async () => {
    const { respond, element, text } = await setup('/devices', { mobile: true });

    await respond();

    expect(element().querySelector('table')).toBeNull();
    expect(text('li h2')).toEqual(['COL-1001', 'COL-1002', 'COL-1003', 'COL-1004']);
    expect(text('li')[1]).toContain('Unassigned');
    expect(text('li')[3]).toContain('Never received');
  });

  it('turns pages through the address and follows Back', async () => {
    const { respond, element, settle, router, request } = await setup();
    await respond();

    element().querySelector<HTMLButtonElement>('button[aria-label="Next page"]')?.click();
    await settle();

    expect(router.url).toBe('/devices?page=2');
    expect(request().request.params.get('page')).toBe('2');

    TestBed.inject(Location).back();
    await settle();
    expect(router.url).toBe('/devices');
  });

  it('corrects an address it cannot understand, without asking twice', async () => {
    const { request, router, settle, requests } = await setup('/devices?page=-4&pageSize=33');

    expect(request().request.params.toString()).toBe('page=1&pageSize=25');
    await settle();
    expect(router.url).toBe('/devices');
    expect(requests()).toHaveLength(0);
  });

  it('moves a page past the end to the last page', async () => {
    const { respond, router, request } = await setup('/devices?page=99');

    await respond(answer([], 510, 99));

    expect(router.url).toBe('/devices?page=21');
    expect(request().request.params.get('page')).toBe('21');
  });

  it('says when there are no collars', async () => {
    const { respond, element } = await setup();

    await respond(answer([], 0));

    expect(element().textContent).toContain('There are no collars yet.');
  });

  it('reports a failure, then recovers on retry and takes focus', async () => {
    const { harness, request, respond, settle, element, button, rows } = await setup();
    const root = harness.fixture.nativeElement as HTMLElement;
    document.body.append(root);
    request().flush('boom', { status: 500, statusText: 'Server Error' });
    await settle();

    expect(element().querySelector('[role="alert"]')?.textContent).toContain('could not be loaded');
    expect(element().textContent).not.toMatch(/boom|no collars/);
    const retry = button('Retry');
    retry?.focus();
    retry?.click();
    await settle();
    expect(button('Retrying…')).toBe(retry);

    await respond();

    expect(rows()).toHaveLength(4);
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Results');
    root.remove();
  });
});
