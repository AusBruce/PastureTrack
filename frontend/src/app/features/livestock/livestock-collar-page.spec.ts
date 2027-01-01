import { DeviceListItem } from '../../api/devices-api';
import { LivestockDetail } from '../../api/livestock-api';
import { openForm } from '../../testing/form-harness';
import { pickerControls } from '../../testing/picker-harness';
import { LivestockCollarPage } from './livestock-collar-page';
import { LivestockDetailPage } from './livestock-detail-page';

const PATH = '/api/v1/livestock/1';
const LIST = '/api/v1/devices';
const COMMAND = '/api/v1/device-assignments';
const QUERY = 'page=2&pageSize=10';
const problem = (type: string, extra: object = {}) => ({
  type: `urn:pasturetrack:problem:${type}`,
  ...extra,
});

const WORN = {
  id: 7,
  identifier: 'COL-1001',
  label: 'Red strap',
  status: 'Online',
  batteryPercent: 78,
  lastReceivedAt: '2027-01-15T03:00:00Z',
  assignmentId: 31,
} as const;

const animal = (changes: Partial<LivestockDetail> = {}): LivestockDetail => ({
  id: 1,
  identifier: 'LV-0001',
  name: 'Willow 1',
  type: 'Cattle',
  archivedAt: null,
  version: 0,
  timeZone: 'Australia/Melbourne',
  paddock: null,
  collar: null,
  lastLocation: null,
  activeAlerts: [],
  ...changes,
});

const collar = (id: number, changes: Partial<DeviceListItem> = {}): DeviceListItem => ({
  id,
  identifier: `COL-${id.toString()}`,
  label: null,
  livestock: null,
  batteryPercent: 91,
  isLowBattery: false,
  connectivity: 'Online',
  lastReceivedAt: null,
  ...changes,
});

const listOf = (items: DeviceListItem[], totalCount = items.length) => ({
  items,
  page: 1,
  pageSize: 10,
  totalCount,
  timeZone: 'UTC',
});

async function setup({ mode = 'assign', writes = true, body = animal() } = {}) {
  const page = await openForm(
    [
      { path: 'livestock/:id', component: LivestockDetailPage },
      {
        path: 'livestock/:id/collar/assign',
        component: LivestockCollarPage,
        data: { mode: 'assign' },
      },
      {
        path: 'livestock/:id/collar/replace',
        component: LivestockCollarPage,
        data: { mode: 'replace' },
      },
    ],
    `/livestock/1/collar/${mode}?${QUERY}`,
  );
  await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: writes });
  await page.answer('GET', PATH, body);
  const controls = pickerControls(page);
  const offer = (items = [collar(1491, { label: 'Spare' }), collar(1492)]) =>
    page.answer('GET', LIST, listOf(items));
  const review = async (title = 'COL-1492') => {
    await controls.pick(title);
    await page.click('Review');
  };
  const sent = () => page.one('POST', COMMAND).request.body as object;
  return { ...page, ...controls, offer, review, sent };
}

/** The page for an animal that the server does not have. */
async function openMissing() {
  const page = await openForm(
    [
      {
        path: 'livestock/:id/collar/assign',
        component: LivestockCollarPage,
        data: { mode: 'assign' },
      },
    ],
    '/livestock/99/collar/assign',
  );
  await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
  await page.answer('GET', '/api/v1/livestock/99', { title: 'Animal not found' }, 404);
  return { ...page, ...pickerControls(page), offer: vi.fn(), review: vi.fn(), sent: vi.fn() };
}

describe('LivestockCollarPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('asks for unassigned collars one page at a time, and shows each in words', async () => {
    page = await setup();

    const asked = page.take('GET', LIST);
    expect(asked.params).toEqual({ assignment: 'Unassigned', page: '1', pageSize: '10' });
    await asked.answer(
      listOf([collar(1491, { label: 'Spare', batteryPercent: 12, isLowBattery: true })]),
    );

    expect(page.text('label strong, label .detail')).toEqual([
      'COL-1491',
      'Spare',
      'Online',
      'Battery 12%, low',
    ]);
    expect(page.text('.summary')).toEqual(['1–1 of 1']);
    expect(page.button('Review')?.getAttribute('aria-disabled')).toBe('true');
  });

  it('sends no page beyond the ends, or while one is loading, from buttons that look disabled', async () => {
    page = await setup();
    await page.take('GET', LIST).answer(listOf([collar(1491)], 12));

    // The buttons stay focusable, so they are still clicked.
    await page.click('Previous');
    expect(page.open('GET', LIST)).toHaveLength(0);

    page.button('Next')?.focus();
    await page.click('Next');
    const second = page.take('GET', LIST);
    expect(second.params['page']).toBe('2');
    // The pager stays while the page loads, and the focus stays on it.
    expect(page.focused()).toBe(page.button('Next'));
    await page.click('Next');
    await page.click('Previous');
    expect(page.open('GET', LIST)).toHaveLength(0);

    await second.answer(listOf([collar(1501)], 12));
    await page.click('Next');
    expect(page.open('GET', LIST)).toHaveLength(0);
    expect(page.text('label strong')).toEqual(['COL-1501']);
  });

  it('keeps the failure on screen while the records are still being read again', async () => {
    page = await setup();
    await page.offer();
    await page.review();
    await page.click('Assign collar');
    await page.answer('POST', COMMAND, problem('device-already-assigned'), 409);

    await page.click('Checking…');

    expect(page.page()).toContain('That collar is now on an animal.');
  });

  it('searches once typing stops, and abandons the search it supersedes', async () => {
    page = await setup();
    await page.offer();

    await page.search(' spare ');
    const first = page.one('GET', LIST);
    expect(first.request.params.get('search')).toBe('spare');
    await page.search('strap');

    expect(first.cancelled).toBe(true);
    expect(page.take('GET', LIST).params['search']).toBe('strap');
  });

  it('turns pages on the server', async () => {
    page = await setup();
    await page.answer('GET', LIST, listOf([collar(1491)], 20));

    await page.click('Next');

    expect(page.take('GET', LIST).params['page']).toBe('2');
  });

  it('AC-022.1: reviews the pair, sends it once, and returns to the animal', async () => {
    page = await setup();
    await page.offer();
    await page.review();

    expect(page.text('dl dt, dl dd')).toEqual([
      'Animal',
      'LV-0001 · Willow 1',
      'New collar',
      'COL-1492 · No label (starts now)',
    ]);
    expect(page.focused()).toBe(page.find('h2'));

    await page.click('Assign collar');
    await page.click('Saving…');
    await page.click('Cancel');

    expect((page.find('fieldset') as HTMLFieldSetElement).disabled).toBe(true);
    const sent = page.take('POST', COMMAND);
    expect(sent.body).toEqual({ livestockId: 1, deviceId: 1492, replaceExisting: false });
    expect(page.url()).toContain('/collar/assign');
    await sent.answer({ id: 40 }, 201);
    await page.arrive(`/livestock/1?${QUERY}`);
    await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
    await page.answer('GET', PATH, animal({ collar: { ...WORN, assignmentId: 40 } }));
    expect(page.page()).toContain('Collar assigned.');
  });

  it('AC-022.3: names both collars before replacing, and sends the assignment shown', async () => {
    page = await setup({ mode: 'replace', body: animal({ collar: WORN }) });
    await page.offer();
    await page.review();

    expect(page.text('dl dd')).toEqual([
      'LV-0001 · Willow 1',
      'COL-1001 · Red strap (ends now)',
      'COL-1492 · No label (starts now)',
    ]);
    await page.click('Replace collar');

    expect(page.sent()).toEqual({
      livestockId: 1,
      deviceId: 1492,
      replaceExisting: true,
      expectedAssignmentId: 31,
    });
  });

  it('keeps the choice and returns focus when going back from the review', async () => {
    page = await setup();
    await page.offer();
    await page.review();

    await page.click('Back');

    expect(page.focused()).toBe(page.button('Review'));
    expect((page.find('input[type="radio"]:checked') as HTMLInputElement).checked).toBe(true);
  });

  it('after a conflict reads the records again and needs a new review', async () => {
    page = await setup({ mode: 'replace', body: animal({ collar: WORN }) });
    await page.offer();
    await page.review();
    await page.click('Replace collar');

    await page.answer('POST', COMMAND, problem('assignment-changed'), 409);

    expect(page.page()).toContain('changed by someone else. Nothing was saved.');
    expect(page.focused()).toBe(page.find('app-assignment-problem .panel'));
    expect(page.button('Review')?.getAttribute('aria-disabled')).toBe('true');
    const now = { ...WORN, identifier: 'COL-9', label: null, assignmentId: 44 };
    await page.answer('GET', PATH, animal({ collar: now }));
    await page.offer();
    await page.click('Review again');
    await page.click('Review');
    expect(page.text('dl dd')[1]).toBe('COL-9 · No label (ends now)');
    await page.click('Replace collar');
    expect(page.sent()).toMatchObject({ expectedAssignmentId: 44 });
  });

  it('says who has a collar that was taken, with a way there', async () => {
    page = await setup();
    await page.offer();
    await page.review();
    await page.click('Assign collar');

    await page.answer(
      'POST',
      COMMAND,
      problem('device-already-assigned', { wearer: { id: 9, identifier: 'LV-0009' } }),
      409,
    );

    expect(page.page()).toContain('That collar is now on LV-0009. Nothing was saved.');
    expect(page.find('app-assignment-problem a').getAttribute('href')).toBe('/livestock/9');
  });

  it('recognises a change that took effect although the answer was lost', async () => {
    page = await setup();
    await page.offer();
    await page.review();
    await page.click('Assign collar');

    await page.lose('POST', COMMAND);

    expect(page.page()).toContain('may already have been saved');
    expect(page.open('POST', COMMAND)).toHaveLength(0);
    await page.answer(
      'GET',
      PATH,
      animal({ collar: { ...WORN, id: 1492, identifier: 'COL-1492' } }),
    );
    expect(page.page()).toContain('the change appears to have been saved');
    expect(page.page()).toContain('already wears COL-1492');
  });

  it('never resends by itself, and keeps working when the re-read fails', async () => {
    page = await setup();
    await page.offer();
    await page.review();
    await page.click('Assign collar');
    await page.lose('POST', COMMAND);

    await page.lose('GET', PATH);

    expect(page.page()).toContain('This page could not be loaded.');
    expect(page.open('POST', COMMAND)).toHaveLength(0);
    await page.click('Retry');
    await page.answer('GET', PATH, animal());
    expect(page.page()).toContain('may already have been saved');
  });

  it('shows the search in force when the choices are drawn again', async () => {
    page = await setup();
    await page.offer();
    await page.search('spare');
    await page.offer();
    await page.review();
    await page.click('Assign collar');
    await page.lose('POST', COMMAND);
    await page.lose('GET', PATH);

    await page.click('Retry');
    await page.answer('GET', PATH, animal());

    expect((page.find('input[type="search"]') as HTMLInputElement).value).toBe('spare');
  });

  it.each([
    ['assign', animal({ collar: WORN }), 'This animal already wears COL-1001.', 'replace'],
    ['replace', animal(), 'This animal has no collar to replace.', 'assign'],
  ])('does not turn "%s" into something else', async (mode, body, message, other) => {
    page = await setup({ mode, body });

    expect(page.page()).toContain(message);
    expect(page.find('.panel a').getAttribute('href')).toBe(
      `/livestock/1/collar/${other}?${QUERY}`,
    );
    expect(page.open('GET', LIST)).toHaveLength(0);
  });

  it.each([
    [{ writes: false }, 'not available on this server'],
    [{ body: animal({ archivedAt: '2027-01-01T00:00:00Z' }) }, 'archived and cannot be given'],
  ])('offers nothing to choose when it cannot be done', async (options, message) => {
    page = await setup(options);

    expect(page.page()).toContain(message);
    expect(page.element().querySelector('app-record-picker')).toBeNull();
    expect(page.open('GET', LIST)).toHaveLength(0);
  });

  it('says that an unknown animal cannot be found', async () => {
    page = await openMissing();

    expect(page.page()).toContain('This animal could not be found.');
    expect(page.open('GET', LIST)).toHaveLength(0);
  });

  it('cancels back to the animal with focus on its collar actions', async () => {
    page = await setup();
    await page.offer();

    await page.click('Cancel');
    await page.arrive(`/livestock/1?${QUERY}`);
    await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
    await page.answer('GET', PATH, animal());

    expect(page.focused()?.textContent.trim()).toBe('Assign collar');
  });
});
