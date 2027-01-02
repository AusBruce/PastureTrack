import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { LivestockDetail } from '../../api/livestock-api';
import { openForm } from '../../testing/form-harness';
import { LivestockDetailPage } from './livestock-detail-page';

const PATH = '/api/v1/livestock/1';
const COMMAND = '/api/v1/livestock/1/archive';
const ARCHIVED_AT = '2027-01-01T02:00:00Z';

const animal = (changes: Partial<LivestockDetail> = {}): LivestockDetail => ({
  id: 1,
  identifier: 'LV-0001',
  name: 'Willow 1',
  type: 'Cattle',
  archivedAt: null,
  version: 3,
  timeZone: 'Australia/Melbourne',
  paddock: { id: 4, name: 'North', assignmentId: 41 },
  collar: {
    id: 7,
    identifier: 'COL-1001',
    label: null,
    status: 'Online',
    batteryPercent: 78,
    lastReceivedAt: null,
    assignmentId: 31,
  },
  lastLocation: null,
  activeAlerts: [],
  ...changes,
});

const archived = animal({ archivedAt: ARCHIVED_AT, collar: null, paddock: null });

async function setup(body = animal(), livestockWrites = true) {
  const page = await openForm(
    [{ path: 'livestock/:id', component: LivestockDetailPage }],
    '/livestock/1?page=2',
  );
  await page.answer('GET', '/api/v1/capabilities', { livestockWrites });
  await page.answer('GET', PATH, body);
  return page;
}

type Page = Awaited<ReturnType<typeof setup>>;

const flat = (node: Element | null) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
const dialog = () => document.querySelector('mat-dialog-container');
const dialogButtons = () => [...(dialog()?.querySelectorAll('button') ?? [])];
const opener = (page: Page) =>
  [...page.element().querySelectorAll('button')].find((b) => flat(b) === 'Archive animal');

/** The dialog is outside the routed page, and takes a moment to open and to close. */
async function settle(page: Page) {
  await vi.advanceTimersByTimeAsync(500);
  await page.settle();
}

async function press(page: Page, label: string) {
  const button = dialogButtons().find((b) => flat(b) === label);
  expect(button, label).toBeDefined();
  button?.click();
  await settle(page);
}

async function escape(page: Page) {
  // The overlay reads the old numeric code, which the typed initialiser no longer names.
  const init = { key: 'Escape', keyCode: 27, bubbles: true };
  dialog()?.dispatchEvent(new KeyboardEvent('keydown', init));
  await settle(page);
}

async function open(page: Page) {
  opener(page)?.focus();
  opener(page)?.click();
  await settle(page);
}

describe('Archiving an animal', () => {
  let page: Page;

  beforeEach(() => vi.useFakeTimers());
  afterEach(async () => {
    TestBed.inject(MatDialog).closeAll();
    await vi.advanceTimersByTimeAsync(500);
    page.destroy();
    vi.useRealTimers();
  });

  it.each([
    ['a server that accepts writes', true, animal(), true],
    ['a read-only server', false, animal(), false],
    ['an archived animal', true, archived, false],
  ])('is offered as fits %s', async (_, writes, body, offered) => {
    page = await setup(body, writes);

    expect(!!opener(page)).toBe(offered);
  });

  it('AC-020.1: says what will happen, and does nothing until confirmed', async () => {
    page = await setup();

    await open(page);

    expect(flat(dialog()?.querySelector('h2') ?? null)).toBe('Archive LV-0001?');
    expect([...(dialog()?.querySelectorAll('li') ?? [])].map(flat)).toEqual([
      'It leaves the livestock list and the farm totals.',
      'Collar COL-1001 is removed and can be used again.',
      'Its assignment to North ends.',
      'Active alerts about the animal are resolved. Battery and offline alerts stay with the collar.',
      'Its history is kept. An archived animal cannot be restored.',
    ]);
    // Where focus starts depends on layout, which jsdom has none of; the browser check covers it.

    await press(page, 'Cancel');
    expect(dialog()).toBeNull();
    expect(page.focused()).toBe(opener(page));

    await open(page);
    await escape(page);
    expect(dialog()).toBeNull();
    expect(page.open('POST', COMMAND)).toHaveLength(0);
  });

  it('sends what was shown once, and cannot be dismissed while it is out', async () => {
    page = await setup();
    await open(page);

    await press(page, 'Archive animal');
    await press(page, 'Archiving…');
    await press(page, 'Cancel');
    await escape(page);

    expect(dialog()).not.toBeNull();
    const request = page.one('POST', COMMAND);
    expect(request.request.body).toEqual({
      version: 3,
      expectedAssignmentId: 31,
      expectedPaddockId: 4,
    });

    request.flush({ id: 1, archivedAt: ARCHIVED_AT });
    await settle(page);
    expect(dialog()).toBeNull();
    await page.answer('GET', PATH, archived);

    expect(page.page()).toContain('Animal archived.');
    expect(page.page()).toContain('Archived on');
    expect(page.page()).toContain('No collar assigned');
    expect(opener(page)).toBeUndefined();
    expect(page.focused()).toBe(page.find('.content'));
    expect(page.find('a.back').getAttribute('href')).toBe('/livestock?page=2');
  });

  it('says that there was nothing to end where there was nothing', async () => {
    page = await setup(animal({ collar: null, paddock: null }));
    await open(page);

    await press(page, 'Archive animal');

    expect(page.one('POST', COMMAND).request.body).toEqual({
      version: 3,
      expectedAssignmentId: null,
      expectedPaddockId: null,
    });
  });

  it.each([
    [409, 'version-conflict', 'was changed by someone else'],
    [409, 'assignment-changed', 'was changed by someone else'],
    [409, 'assignment-time-conflict', 'ahead of the server’s clock'],
    [503, 'database-busy', 'The system is busy'],
    [404, 'none', 'not available on this server'],
    [500, 'none', 'may already have been archived'],
  ])(
    'after a %i (%s) explains, reads the record again and needs a new review',
    async (status, type, words) => {
      page = await setup();
      await open(page);
      await press(page, 'Archive animal');

      await page.answer('POST', COMMAND, { type: `urn:pasturetrack:problem:${type}` }, status);
      await settle(page);

      expect(flat(dialog()?.querySelector('[role="alert"]') ?? null)).toContain(words);
      expect(document.activeElement).toBe(dialog()?.querySelector('[role="alert"]'));
      expect(dialogButtons().map(flat)).toEqual(['Checking…']);
      // It looks disabled, so it must not act, although it can still be clicked.
      await press(page, 'Checking…');
      expect(dialog()).not.toBeNull();

      await page.answer('GET', PATH, animal({ version: 4 }));
      await press(page, 'Close');
      expect(dialog()).toBeNull();
      expect(page.open('POST', COMMAND)).toHaveLength(0);

      await open(page);
      await press(page, 'Archive animal');
      expect(page.one('POST', COMMAND).request.body).toMatchObject({ version: 4 });
    },
  );

  it('recognises an archive whose answer was lost', async () => {
    page = await setup();
    await open(page);
    await press(page, 'Archive animal');

    await page.lose('POST', COMMAND);
    await page.answer('GET', PATH, archived);

    expect(flat(dialog())).toContain('the animal appears to have been archived');
    await press(page, 'Close');
    expect(opener(page)).toBeUndefined();
    expect(page.focused()).toBe(page.find('.content'));
    expect(page.open('POST', COMMAND)).toHaveLength(0);
  });
});
