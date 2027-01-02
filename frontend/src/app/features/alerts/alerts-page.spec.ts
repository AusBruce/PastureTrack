import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { vi } from 'vitest';
import { Alert, AlertList } from '../../api/alerts-api';
import { HUB_LINK } from '../../core/hub-link';
import { LiveUpdates } from '../../core/live-updates';
import { FakeHub } from '../../testing/fake-hub';
import { openForm } from '../../testing/form-harness';
import { AlertsPage } from './alerts-page';

const alert = (changes: Partial<Alert> = {}): Alert => ({
  id: 1,
  type: 'BoundaryBreach',
  status: 'Open',
  raisedAt: '2027-01-02T00:00:00Z',
  acknowledgedAt: null,
  resolvedAt: null,
  subject: { kind: 'Livestock', id: 4, identifier: 'LV-0004', name: 'Clover' },
  ...changes,
});

const ITEMS = [
  alert(),
  alert({
    id: 2,
    type: 'LowBattery',
    status: 'Acknowledged',
    acknowledgedAt: '2027-01-02T00:10:00Z',
    subject: { kind: 'Device', id: 7, identifier: 'COL-7', name: null },
  }),
  alert({ id: 3, type: 'Offline', status: 'Resolved', resolvedAt: '2027-01-02T00:20:00Z' }),
];

const list = (items: Alert[] = ITEMS, totalCount = items.length, page = 1): AlertList => ({
  items,
  page,
  pageSize: 25,
  totalCount,
  timeZone: 'Australia/Melbourne',
});

const flat = (node: Node) => (node.textContent ?? '').replace(/\s+/g, ' ').trim();

describe('AlertsPage', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    TestBed.inject(MatDialog).closeAll();
  });

  async function setup({ url = '/alerts', items = ITEMS, writable = true, compact = false } = {}) {
    const hub = new FakeHub();
    TestBed.overrideProvider(HUB_LINK, { useValue: hub.create });
    const page = await openForm([{ path: 'alerts', component: AlertsPage }], url, compact);
    const requests = () => page.open('GET', '/api/v1/alerts');
    page.one('GET', '/api/v1/capabilities').flush({ alertWrites: writable });
    requests()[0].flush(list(items));
    await page.settle();
    const rows = () =>
      [...page.element().querySelectorAll('tbody tr, li.card')].map((row) =>
        flat(row.querySelector('th, h2') ?? row),
      );
    const buttons = () => [
      ...page.element().querySelectorAll<HTMLButtonElement>('button[aria-label^="Acknowledge"]'),
    ];
    const dialog = () => {
      const open = document.querySelector('mat-dialog-container');
      if (!open) {
        throw new Error('No dialog is open');
      }
      return open;
    };
    const confirm = async (label = 'Acknowledge') => {
      const answer = [...dialog().querySelectorAll('button')].find(
        (button) => button.textContent.trim() === label,
      );
      answer?.click();
      // The dialog answers once it has finished closing.
      await vi.advanceTimersByTimeAsync(500);
      await page.settle();
    };
    const posts = () => page.open('POST', '/api/v1/alerts/1/acknowledge');
    const advance = async (ms: number) => {
      await vi.advanceTimersByTimeAsync(ms);
      TestBed.tick();
    };
    return { ...page, hub, requests, rows, buttons, dialog, confirm, posts, advance };
  }

  it('AC-013.1 lists each alert with its type, subject, times and status', async () => {
    const { element } = await setup();

    const cells = [...element().querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('th, td')].map(flat),
    );

    expect(cells[0].slice(0, 3)).toEqual(['Boundary breach', 'LV-0004Clover', 'Open']);
    expect(cells[0][3]).toContain('2 January 2027');
    expect(cells[0].slice(4, 6)).toEqual(['Not acknowledged', 'Still active']);
    expect(cells[1].slice(0, 3)).toEqual(['Low battery', 'COL-7', 'Acknowledged']);
    expect(cells[2][2]).toBe('Resolved');
    const links = [...element().querySelectorAll('tbody a')].map((a) => a.getAttribute('href'));
    expect(links).toEqual(['/livestock/4', '/devices/7', '/livestock/4']);
  });

  it('shows the same on a narrow screen as cards', async () => {
    const { rows, element } = await setup({ compact: true });

    expect(rows()).toEqual(['Boundary breach', 'Low battery', 'Collar offline']);
    expect(element().querySelector('table')).toBeNull();
  });

  it('AC-013.2 takes the filters and page from the address and asks for just those', async () => {
    const { requests, go, url } = await setup({
      url: '/alerts?type=LowBattery&status=Active&page=2',
    });
    expect(requests()).toHaveLength(0);

    await go('/alerts?type=Offline&page=3&status=nonsense');

    // The part not understood is dropped from the address as well as from the request.
    expect(url()).toBe('/alerts?page=3&type=Offline');
    const [request] = requests();
    expect(request.request.params.toString()).toBe('page=3&pageSize=25&type=Offline');
  });

  it('AC-013.3 acknowledges after confirmation and says that it stays active', async () => {
    const { buttons, dialog, confirm, posts, settle, element } = await setup();
    expect(buttons().map((b) => b.getAttribute('aria-label'))).toEqual([
      'Acknowledge boundary breach for LV-0004',
    ]);

    buttons()[0].click();
    await settle();
    expect(dialog().textContent).toContain('It does not resolve it');
    expect(posts()).toHaveLength(0);
    await confirm();

    const [post] = posts();
    post.flush(alert({ status: 'Acknowledged', acknowledgedAt: '2027-01-02T01:00:00Z' }));
    await settle();

    expect(element().textContent).toContain('It stays active until its condition clears.');
    expect(buttons()).toHaveLength(0);
    expect(document.activeElement?.getAttribute('href')).toBe('/livestock/4');
  });

  it('sends nothing when the dialog is cancelled', async () => {
    const { buttons, confirm, posts, settle } = await setup();

    buttons()[0].click();
    await settle();
    await confirm('Cancel');

    expect(posts()).toHaveLength(0);
  });

  it('sends one request however often the button is pressed', async () => {
    const { buttons, confirm, posts, settle } = await setup();

    buttons()[0].click();
    buttons()[0].click();
    await settle();
    expect(document.querySelectorAll('mat-dialog-container')).toHaveLength(1);
    await confirm();
    buttons()[0].click();
    await settle();

    expect(buttons()[0].textContent.trim()).toBe('Acknowledging…');
    expect(posts()).toHaveLength(1);
  });

  it.each([
    [409, 'had already resolved'],
    [404, 'no longer exists'],
    [0, 'could not confirm'],
  ])('explains a %s answer and reads the list again', async (status, message) => {
    const { buttons, confirm, posts, requests, settle, element } = await setup();
    buttons()[0].click();
    await settle();
    await confirm();

    posts()[0].flush('', { status, statusText: 'Refused' });
    await settle();

    expect(element().querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(requests()).toHaveLength(1);
  });

  it('keeps a resolution read while the acknowledgement was still being answered', async () => {
    const { buttons, confirm, posts, requests, hub, advance, element } = await setup();
    const acknowledgedAt = '2027-01-02T00:30:00Z';
    TestBed.inject(LiveUpdates).connect();
    await advance(300);
    for (const pending of requests()) {
      pending.flush(list());
    }
    await advance(0);
    buttons()[0].click();
    await advance(0);
    await confirm();
    const [post] = posts();

    // It resolves, and the list says so before the acknowledgement's answer arrives.
    const resolved = alert({
      status: 'Resolved',
      acknowledgedAt,
      resolvedAt: '2027-01-02T00:31:00Z',
    });
    hub.send('alertsChanged');
    await advance(300);
    requests()[0].flush(list([resolved, ...ITEMS.slice(1)]));
    await advance(0);

    post.flush(alert({ status: 'Acknowledged', acknowledgedAt }));
    await advance(0);
    // What is shown is read again, not patched with the older answer.
    requests().forEach((read) => {
      read.flush(list([resolved, ...ITEMS.slice(1)]));
    });
    await advance(0);

    const status = [...element().querySelectorAll('tbody tr:first-child td')].map(flat)[1];
    expect(status).toBe('Resolved');
    expect(flat(element())).toContain('Acknowledged the boundary breach for LV-0004.');
    expect(flat(element())).not.toContain('LV-0004. It stays active');
  });

  it('offers no acknowledgement on a server that does not accept it', async () => {
    const { buttons, element } = await setup({ writable: false });

    expect(buttons()).toHaveLength(0);
    expect(element().textContent).toContain('cannot be acknowledged on this server');
  });

  it('AC-014.1 shows an alert raised elsewhere once told, keeping the list meanwhile', async () => {
    const { hub, requests, rows, settle, element } = await setup();
    TestBed.inject(LiveUpdates).connect();
    await settle();
    requests(); // the read that follows connecting
    await vi.advanceTimersByTimeAsync(300);
    for (const pending of requests()) {
      pending.flush(list());
    }
    await settle();

    hub.send('alertsChanged');
    await vi.advanceTimersByTimeAsync(300);
    const [refresh] = requests();
    expect(rows()).toHaveLength(3);
    expect(element().querySelector('.stale')).toBeNull();
    refresh.flush(list([alert({ id: 9, type: 'Offline' }), ...ITEMS]));
    await settle();

    expect(rows()).toHaveLength(4);
    expect(element().querySelector('.count')?.textContent.trim()).toBe('4 alerts');
  });

  it('distinguishes no alerts at all from none matching the filters', async () => {
    const { element } = await setup({ items: [] });
    expect(element().textContent).toContain('No alerts have been raised.');
  });

  it('offers to clear filters that match nothing', async () => {
    const { element, settle, url } = await setup({ url: '/alerts?status=Resolved', items: [] });
    expect(element().textContent).toContain('No alerts match these filters.');

    const clear = [...element().querySelectorAll('button')].find(
      (b) => b.textContent.trim() === 'Clear filters',
    );
    clear?.click();
    await settle();

    expect(url()).toBe('/alerts');
  });
});
