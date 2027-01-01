import { openForm } from '../../testing/form-harness';
import { DeviceHistoryPage } from './device-history-page';

const API = '/api/v1/device-assignments';

const answer = (items: object[]) => ({
  subject: { id: 7, identifier: 'COL-1001', name: null, archivedAt: null },
  timeZone: 'Australia/Melbourne',
  items,
  page: 1,
  pageSize: 10,
  totalCount: items.length,
});

const open = () =>
  openForm(
    [{ path: 'devices/:id/history', component: DeviceHistoryPage }],
    '/devices/7/history?page=3',
  );

describe('DeviceHistoryPage', () => {
  let page: Awaited<ReturnType<typeof open>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('AC-023.1: asks about the collar and links the animals that wore it', async () => {
    page = await open();
    const request = page.one('GET', API);
    expect(request.request.params.get('deviceId')).toBe('7');

    request.flush(
      answer([
        {
          id: 1,
          livestockId: 4,
          livestockIdentifier: 'LV-0004',
          livestockName: null,
          deviceId: 7,
          deviceIdentifier: 'COL-1001',
          deviceLabel: null,
          startedAt: '2027-01-01T00:00:00Z',
          endedAt: null,
        },
      ]),
    );
    await page.settle();

    expect(page.text('h1')).toEqual(['Assignment history']);
    expect(page.page()).toContain('COL-1001 · No label');
    expect(page.text('tbody th')).toEqual(['LV-0004 Name unavailable']);
    expect(page.find('tbody a').getAttribute('href')).toBe('/livestock/4');
    expect(page.find('a.back').getAttribute('href')).toBe('/devices/7?page=3');
  });

  it('AC-023.5: says when a collar has never been worn', async () => {
    page = await open();

    await page.answer('GET', API, answer([]));

    expect(page.page()).toContain('This collar has never been on an animal.');
  });
});
