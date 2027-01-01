import { AssignmentHistory, AssignmentPeriod } from '../../api/assignments-api';
import { openForm } from '../../testing/form-harness';
import { LivestockHistoryPage } from './livestock-history-page';

const API = '/api/v1/device-assignments';

const period = (changes: Partial<AssignmentPeriod> = {}): AssignmentPeriod => ({
  id: 31,
  livestockId: 1,
  livestockIdentifier: 'LV-0001',
  livestockName: 'Willow 1',
  deviceId: 7,
  deviceIdentifier: 'COL-1001',
  deviceLabel: 'Red strap',
  startedAt: '2027-04-03T16:30:00Z',
  endedAt: null,
  ...changes,
});

const history = (changes: Partial<AssignmentHistory> = {}): AssignmentHistory => ({
  subject: { id: 1, identifier: 'LV-0001', name: 'Willow 1', archivedAt: null },
  timeZone: 'Australia/Melbourne',
  items: [
    period(),
    period({
      id: 12,
      deviceId: 8,
      deviceIdentifier: 'COL-1002',
      deviceLabel: null,
      startedAt: '2027-01-05T00:00:00Z',
      endedAt: '2027-04-03T15:30:00Z',
    }),
  ],
  page: 1,
  pageSize: 10,
  totalCount: 2,
  ...changes,
});

const routes = [{ path: 'livestock/:id/history', component: LivestockHistoryPage }];

const open = (url = '/livestock/1/history', compact = false) => openForm(routes, url, compact);

type Page = Awaited<ReturnType<typeof open>>;

/** The one request out, with what it asked for. Finding it takes it from the controller. */
function take(page: Page) {
  const request = page.one('GET', API);
  const { params } = request.request;
  return {
    request,
    params: Object.fromEntries(params.keys().map((key) => [key, params.get(key)])),
    answer: async (body: object, status = 200) => {
      request.flush(body, { status, statusText: 'x' });
      await page.settle();
    },
  };
}

describe('LivestockHistoryPage', () => {
  let page: Page;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('AC-023.1 and 2: lists each collar newest first, linked, current or ended', async () => {
    page = await open('/livestock/1/history?page=2');
    expect(page.page()).toContain('Loading history…');

    const asked = take(page);
    expect(asked.params).toEqual({ livestockId: '1', page: '1', pageSize: '10' });
    await asked.answer(history());

    expect(page.text('h1')).toEqual(['Collar history']);
    expect(page.page()).toContain('LV-0001 · Willow 1');
    expect(page.page()).toContain('2 assignments');
    expect(page.text('tbody th')).toEqual(['COL-1001 Red strap', 'COL-1002 No label']);
    expect(page.text('tbody tr td:last-child')).toEqual(['Current', 'Ended']);
    expect(page.find('tbody a').getAttribute('href')).toBe('/devices/7');
    expect(page.find('a.back').getAttribute('href')).toBe('/livestock/1?page=2');
  });

  it('AC-023.3: shows the farm’s clock, telling the repeated hour apart', async () => {
    page = await open();
    await take(page).answer(history());

    const [current, ended] = page.text('tbody tr');
    // Daylight saving ends in Melbourne on 4 April 2027, so 2:30 am happens twice.
    expect(current).toContain('4 April 2027 at 2:30 am AEST');
    expect(current).toContain('Not ended');
    expect(ended).toContain('4 April 2027 at 2:30 am AEDT');
    expect(page.find('tbody time').getAttribute('datetime')).toBe('2027-04-03T16:30:00Z');
  });

  it('AC-023.4: offers nothing that would change the history', async () => {
    page = await open();
    await take(page).answer(history());

    const controls = [...page.element().querySelectorAll('button, input, select')];
    expect(controls.every((control) => control.closest('mat-paginator'))).toBe(true);
  });

  it('AC-023.5: says when an animal has never had a collar', async () => {
    page = await open();

    await take(page).answer(history({ items: [], totalCount: 0 }));

    expect(page.page()).toContain('This animal has never had a collar.');
    expect(page.element().querySelector('table, mat-paginator')).toBeNull();
  });

  it('uses cards on a narrow screen', async () => {
    page = await open('/livestock/1/history', true);

    await take(page).answer(history());

    expect(page.element().querySelector('table')).toBeNull();
    expect(page.text('li h2')).toEqual(['COL-1001 Red strap', 'COL-1002 No label']);
    expect(page.text('li dd:first-of-type')).toEqual(['Current', 'Ended']);
  });

  it('offers a retry after a failure and puts focus on what it brings', async () => {
    page = await open();
    await take(page).answer({}, 500);
    expect(page.page()).toContain('The history could not be loaded.');

    const retry = page.find('.panel button');
    retry.focus();
    retry.click();
    await page.settle();
    expect(page.page()).toContain('Retrying…');
    await take(page).answer(history());

    expect(page.element().querySelector('table')).not.toBeNull();
    expect(page.focused()).toBe(page.find('.results'));
  });

  it.each(['/livestock/9/history', '/livestock/abc/history'])(
    'says that %s is not a record',
    async (url) => {
      page = await open(url);
      for (const request of page.open('GET', API)) {
        request.flush({}, { status: 404, statusText: 'x' });
      }
      await page.settle();

      expect(page.page()).toContain('This record could not be found.');
    },
  );

  it('keeps the page in the address, beside the list’s own query', async () => {
    page = await open('/livestock/1/history?page=2');
    await take(page).answer(history({ totalCount: 25 }));

    page.find('button[aria-label="Next page"]').click();
    await page.settle();

    expect(page.url()).toBe('/livestock/1/history?page=2&historyPage=2');
    expect(take(page).params['page']).toBe('2');
    expect(page.find('a.back').getAttribute('href')).toBe('/livestock/1?page=2');
  });

  it('drops the answer for a page that has been left', async () => {
    page = await open();
    const first = take(page);

    await page.go('/livestock/1/history?historyPage=3');

    expect(first.request.cancelled).toBe(true);
    expect(take(page).params['page']).toBe('3');
  });

  it('moves from a page past the end to the last one', async () => {
    page = await open('/livestock/1/history?historyPage=9');

    await take(page).answer(history({ items: [], page: 9, totalCount: 12 }));

    expect(page.url()).toBe('/livestock/1/history?historyPage=2');
  });
});
