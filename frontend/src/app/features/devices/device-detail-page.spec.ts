import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
  TestRequest,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { DeviceDetail } from '../../api/devices-api';
import { appConfig } from '../../app.config';
import { DeviceDetailPage } from './device-detail-page';

const device = (changes: Partial<DeviceDetail> = {}): DeviceDetail => ({
  id: 1,
  identifier: 'COL-1001',
  label: 'Red strap',
  version: 0,
  livestock: { id: 4, identifier: 'LV-0001', name: 'Willow 1' },
  batteryPercent: 82,
  isLowBattery: false,
  connectivity: 'Online',
  lastReceivedAt: '2027-01-15T03:00:00Z',
  lastLocation: {
    latitude: -37.1234564,
    longitude: 145.5,
    recordedAt: '2027-01-15T01:00:00Z',
    freshness: 'Unknown',
  },
  timeZone: 'Australia/Melbourne',
  assignmentId: 31,
  ...changes,
});

const SILENT = device({
  id: 2,
  identifier: 'COL-1002',
  label: null,
  livestock: null,
  batteryPercent: null,
  connectivity: 'AwaitingFirstSignal',
  lastReceivedAt: null,
  lastLocation: null,
});

async function setup(url = '/devices/1') {
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      provideRouter([
        { path: 'devices/:id', component: DeviceDetailPage },
        { path: 'elsewhere', children: [] },
      ]),
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  const harness = await RouterTestingHarness.create();
  const router = TestBed.inject(Router);
  const http = TestBed.inject(HttpTestingController);
  await router.navigateByUrl(url);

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
  const requests = () => http.match((r) => r.url.startsWith('/api/v1/devices/'));
  const request = (): TestRequest => {
    const open = requests().filter((r) => !r.cancelled);
    expect(open).toHaveLength(1);
    return open[0];
  };
  const respond = async (body = device()) => {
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
    harness,
    http,
    router,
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

describe('DeviceDetailPage', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('asks once for the collar in the address and announces that it is loading', async () => {
    const { request, text, element } = await setup('/devices/42');

    expect(request().request.url).toBe('/api/v1/devices/42');
    expect(text('[role="status"]')).toEqual(['Loading device details.']);
    expect(element().querySelector('section')).toBeNull();
  });

  it('shows health, the current animal and the device location in farm time', async () => {
    const { respond, text, page, link } = await setup();

    await respond();

    expect(text()).toEqual(['COL-1001']);
    expect(text('h2')).toEqual([
      'Device information',
      'Collar health',
      'Assignment',
      'Last known device location',
    ]);
    expect(text('dd')).toEqual([
      'COL-1001',
      'Red strap',
      '82%',
      '15 January 2027 at 2:00 pm AEDT',
      'LV-0001',
      'Willow 1',
      '-37.123456',
      '145.500000',
      '15 January 2027 at 12:00 pm AEDT',
    ]);
    expect(link('LV-0001')?.getAttribute('href')).toBe('/livestock/4');
    expect(page()).toContain('possibly while another animal wore it');
  });

  it('does not call an old position current although the collar is online', async () => {
    const { respond, page } = await setup();

    await respond();

    expect(page()).toContain('Connectivity: Online');
    expect(page()).toContain('Freshness unknown.');
    expect(page()).not.toContain('Stale location');
  });

  it('AC-007.4: marks a stale location in words', async () => {
    const { respond, page } = await setup();
    const fresh = device();

    await respond(
      device({
        connectivity: 'Offline',
        isLowBattery: true,
        lastLocation: fresh.lastLocation && { ...fresh.lastLocation, freshness: 'Stale' },
      }),
    );

    expect(page()).toContain('Stale location.');
    expect(page()).toContain('Low battery');
    expect(page()).not.toContain('Freshness unknown');
  });

  it('says what an unassigned, silent collar does not have', async () => {
    const { respond, page } = await setup('/devices/2');

    await respond(SILENT);

    for (const missing of [
      'No label',
      'Awaiting first signal',
      'This collar has never sent a first signal.',
      'Battery unknown',
      'Never received',
      'Unassigned',
      'Location unavailable',
    ]) {
      expect(page()).toContain(missing);
    }
    expect(page()).not.toContain('%');
  });

  it('says both that an overdue collar is offline and that it never signalled', async () => {
    const { respond, page } = await setup();

    await respond(
      device({
        connectivity: 'Offline',
        batteryPercent: null,
        lastReceivedAt: null,
        lastLocation: null,
      }),
    );

    expect(page()).toContain('Connectivity: Offline');
    expect(page()).toContain('This collar has never sent a first signal.');
    expect(page()).toContain('Location unavailable');
  });

  it('shows not found, with a way back to the same list page and no retry', async () => {
    const { fail, text, link, button, page } = await setup('/devices/99?page=3&pageSize=10');

    await fail(404);

    expect(text()).toEqual(['Device not found']);
    expect(link('Return to the device list')?.getAttribute('href')).toBe(
      '/devices?page=3&pageSize=10',
    );
    expect(button('Retry')).toBeUndefined();
    expect(page()).not.toContain('secret detail');
  });

  it.each(['abc', '0', '-3'])('treats %s as not found, without asking', async (id) => {
    const { requests, text } = await setup(`/devices/${id}`);

    expect(requests()).toHaveLength(0);
    expect(text()).toEqual(['Device not found']);
  });

  it.each([
    [0, 'could not be reached'],
    [500, 'could not load this device'],
  ])('tells a %i failure apart and recovers on retry, keeping focus', async (status, message) => {
    const { harness, fail, respond, button, settle, element, page } = await setup();
    const root = harness.fixture.nativeElement as HTMLElement;
    document.body.append(root);

    await fail(status);
    expect(element().querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(page()).not.toContain('secret detail');

    const retry = button('Retry');
    retry?.focus();
    retry?.click();
    await settle();
    expect(button('Retrying…')).toBe(retry);
    expect(document.activeElement).toBe(retry);

    await respond();

    expect(element().querySelector('[role="alert"]')).toBeNull();
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Device details');
    root.remove();
  });

  it('cancels the old request and never shows the previous collar', async () => {
    const { respond, requests, go, page, text } = await setup();
    await respond();

    await go('/devices/2');
    expect(page()).not.toContain('COL-1001');
    const [pending] = requests();
    await go('/devices/3');

    expect(pending.cancelled).toBe(true);
    await respond(SILENT);
    expect(text()).toEqual(['COL-1002']);
  });

  it('rebuilds the way back only from what the list understands', async () => {
    const { respond, link } = await setup('/devices/1?page=2&returnUrl=https%3A%2F%2Fexample.com');

    await respond();

    expect(link('Back to devices')?.getAttribute('href')).toBe('/devices?page=2');
  });

  it.each([
    [{ deviceWrites: true }, '/devices/1/edit?page=2'],
    [{ deviceWrites: false }, undefined],
    [{ livestockWrites: true }, undefined],
  ])('on %o offers to edit at %s', async (capabilities, href) => {
    const { http, respond, settle, link } = await setup('/devices/1?page=2');
    await respond();
    expect(link('Edit device')).toBeUndefined();

    http.expectOne('/api/v1/capabilities').flush(capabilities);
    await settle();

    expect(link('Edit device')?.getAttribute('href')).toBe(href);
  });

  it('says that something was saved only on arriving from the form', async () => {
    const { respond, go, router, settle, page, text } = await setup('/devices/3');
    await router.navigateByUrl('/elsewhere');
    await router.navigateByUrl('/devices/1', { info: { saved: 'updated' } });
    await settle();
    await respond();
    expect(page()).toContain('Changes saved.');
    expect(text('[role="status"]')).toEqual(['Changes saved. Device details loaded.']);

    await go('/devices/2');
    await respond(SILENT);
    expect(page()).not.toContain('Changes saved.');
  });
});
