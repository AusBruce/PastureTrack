import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { Component } from '@angular/core';
import type { MovementHistory, MovementPoint } from '../../api/movements-api';
import { openForm } from '../../testing/form-harness';
import { LivestockMovementsPage } from './livestock-movements-page';

@Component({ template: 'Record' })
class Elsewhere {}

const path = (id: number) => `/api/v1/livestock/${id.toString()}/movements`;

const point = (minute: number, changes: Partial<MovementPoint> = {}): MovementPoint => ({
  latitude: -36.7 - minute / 100_000,
  longitude: 144.2 + minute / 100_000,
  recordedAt: new Date(Date.UTC(2027, 0, 14, 23, minute)).toISOString(),
  deviceId: 1,
  deviceIdentifier: 'COL-1',
  break: null,
  ...changes,
});

const TRACK = [
  point(0),
  point(1),
  point(20, { break: 'Gap' }),
  point(21, { break: 'CollarChange', deviceId: 2, deviceIdentifier: 'COL-2' }),
  point(22, { deviceId: 2, deviceIdentifier: 'COL-2' }),
];

const history = (
  points: MovementPoint[] = TRACK,
  changes: Partial<MovementHistory> = {},
): MovementHistory => ({
  subject: { id: 7, identifier: 'LV-0007', name: null, type: 'Cattle', archivedAt: null },
  timeZone: 'Australia/Melbourne',
  from: '2027-01-14T03:00:00Z',
  to: '2027-01-15T03:00:00Z',
  fromLocal: '2027-01-14T14:00',
  toLocal: '2027-01-15T14:00',
  gapMinutes: 10,
  page: 1,
  pageSize: 5000,
  totalCount: points.length,
  points,
  ...changes,
});

async function setup(url = '/livestock/7/movements') {
  const page = await openForm(
    [
      { path: 'livestock/:id/movements', component: LivestockMovementsPage },
      { path: 'livestock/:id', component: Elsewhere },
    ],
    url,
  );
  const request = (id = 7) => page.one('GET', path(id));
  const answer = async (body: object = history(), status = 200, id = 7) => {
    await page.answer('GET', path(id), body, status);
  };
  const set = async (field: 'from' | 'to', value: string) => {
    const input = page.find(`input[formcontrolname="${field}"]`) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await page.settle();
  };
  const field = (name: string) =>
    (page.find(`input[formcontrolname="${name}"]`) as HTMLInputElement).value;
  const count = (selector: string) => page.element().querySelectorAll(selector).length;
  return { ...page, request, answer, set, field, count };
}

describe('LivestockMovementsPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('asks for the last day by default and shows the range the server chose', async () => {
    page = await setup();
    expect(page.page()).toContain('Loading movement history');
    const first = page.request();
    expect(first.request.params.keys()).toEqual(['page']);

    first.flush(history());
    await page.settle();

    expect([page.field('from'), page.field('to')]).toEqual([
      '2027-01-14T14:00',
      '2027-01-15T14:00',
    ]);
    expect(page.page()).toContain('Movement history: LV-0007');
  });

  it('draws one line per stretch and says why each one breaks', async () => {
    page = await setup();
    await page.answer();

    // Three stretches: after the gap and after the collar change. The one-point stretch has no line.
    expect(page.count('path.pt-map-track')).toBe(3);
    expect(page.text('.pt-map-end')).toEqual(['Start', 'End']);
    expect(page.count('ol li')).toBe(3);
    expect(page.text('ol .break')).toEqual(['Gap in readings', 'Collar assignment changed']);
    expect(page.count('tbody tr')).toBe(5);
    // Farm time, not the viewer's.
    expect(page.text('tbody td:first-child')[0]).toBe('15 January 2027 at 10:00 am AEDT');
  });

  it('asks for the chosen range and keeps it in the address', async () => {
    page = await setup();
    await page.answer();

    await page.set('from', '2027-01-01T08:00');
    await page.set('to', '2027-01-02T08:00');
    await page.submit();

    expect(page.url()).toBe('/livestock/7/movements?from=2027-01-01T08:00&to=2027-01-02T08:00');
    const ranged = page.request();
    expect(ranged.request.params.get('from')).toBe('2027-01-01T08:00');
    ranged.flush(history([]));
    await page.settle();
    expect(page.page()).toContain('No readings were recorded for this animal in this range');
    expect(page.count('app-map-canvas')).toBe(0);
  });

  it.each([
    ['2027-01-02T08:00', '2027-01-01T08:00', 'must not be before'],
    ['2027-01-01T08:00', '2027-02-01T08:01', 'at most 31 days'],
  ])('sends nothing for the range %s to %s', async (from, to, message) => {
    page = await setup();
    await page.answer();

    await page.set('from', from);
    await page.set('to', to);
    await page.submit();

    expect(page.page()).toContain(message);
    expect(page.open('GET', path(7))).toHaveLength(0);
  });

  it('says how many readings there are when they do not fit one page', async () => {
    page = await setup();
    await page.answer(history(TRACK, { pageSize: 5, totalCount: 12 }));
    expect(page.page()).toContain('Readings 1–5 of 12');

    await page.click('Later readings');

    // The instants the server resolved: the farm-clock text is cut to the minute.
    const next = page.request();
    const { params } = next.request;
    expect([params.get('page'), params.get('from'), params.get('to')]).toEqual([
      '2',
      '2027-01-14T03:00:00Z',
      '2027-01-15T03:00:00Z',
    ]);
    next.flush(history(TRACK, { page: 2, pageSize: 5, totalCount: 12 }));
    await page.settle();
    expect([page.field('from'), page.field('to')]).toEqual([
      '2027-01-14T14:00',
      '2027-01-15T14:00',
    ]);
  });

  it('turns the page of a range that was typed without rewriting it', async () => {
    page = await setup('/livestock/7/movements?from=2027-01-14T14:00:45');
    await page.answer(history(TRACK, { pageSize: 5, totalCount: 12 }));

    await page.click('Later readings');

    const params = page.request().request.params;
    expect([params.get('from'), params.get('to')]).toEqual(['2027-01-14T14:00:45', null]);
  });

  it('names each landmark once and keeps the readings table scrollable by keyboard', async () => {
    page = await setup();
    await page.answer();

    const element = page.element();
    const names = Array.from(
      element.querySelectorAll('section[aria-labelledby], section[aria-label], [role="region"]'),
      (region) =>
        region.getAttribute('aria-label') ??
        element
          .querySelector(`#${region.getAttribute('aria-labelledby') ?? ''}`)
          ?.textContent.trim(),
    );
    expect(names).toContain('Readings');
    expect(new Set(names).size).toBe(names.length);

    const scroller = page.find('.scroll');
    expect(scroller.getAttribute('tabindex')).toBe('0');
    expect(scroller.getAttribute('role')).toBe('group');
    expect(scroller.getAttribute('aria-label')).toBe('Readings table');
    expect(scroller.querySelectorAll('table th[scope="col"]')).toHaveLength(4);
  });

  it('keeps history available for an archived animal', async () => {
    page = await setup();
    await page.answer(
      history(TRACK, {
        subject: { ...history().subject, archivedAt: '2027-01-14T00:00:00Z' },
      }),
    );

    expect(page.page()).toContain('Archived on 14 January 2027');
    expect(page.count('ol li')).toBe(3);
  });

  it('offers a retry after a failure, and says when there is no such animal', async () => {
    page = await setup();
    await page.answer({}, 500);
    await page.click('Retry');
    await page.answer();
    expect(page.count('ol li')).toBe(3);
    page.destroy();

    await page.go('/livestock/8/movements');
    await page.answer({}, 404, 8);
    expect(page.page()).toContain('could not be found');
  });

  it('drops the request for a range that has been replaced', async () => {
    page = await setup();
    const first = page.request();

    await page.go('/livestock/7/movements?from=2027-01-01T00:00&to=2027-01-02T00:00');

    expect(first.cancelled).toBe(true);
    await page.answer();
  });

  it('can move to another animal, keeping the range', async () => {
    page = await setup('/livestock/7/movements?from=2027-01-01T00:00&to=2027-01-02T00:00');
    await page.answer();

    await page.click('Choose another animal');
    const search = page.one('GET', '/api/v1/livestock');
    search.flush({
      items: [{ id: 8, identifier: 'LV-0008', name: 'Clover', type: 'Sheep' }],
      page: 1,
      pageSize: 10,
      totalCount: 1,
    });
    await page.settle();
    (page.find('app-record-picker input[type="radio"]') as HTMLInputElement).click();
    await page.settle();

    expect(page.url()).toBe('/livestock/8/movements?from=2027-01-01T00:00&to=2027-01-02T00:00');
    await page.answer(history([]), 200, 8);
  });

  it('links back to the animal, and to the map when that is where it was opened', async () => {
    page = await setup('/livestock/7/movements?via=map');
    await page.answer();

    expect(
      [...page.element().querySelectorAll('a.back')].map((a) => a.getAttribute('href')),
    ).toEqual(['/livestock/7?via=map', '/map?animal=7']);
  });
});
