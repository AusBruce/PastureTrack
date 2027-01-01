import { DeviceDetail } from '../../api/devices-api';
import { openForm } from '../../testing/form-harness';
import { pickerControls } from '../../testing/picker-harness';
import { DeviceAssignPage } from './device-assign-page';
import { DeviceDetailPage } from './device-detail-page';
import { DeviceUnassignPage } from './device-unassign-page';

const PATH = '/api/v1/devices/1';
const LIST = '/api/v1/livestock';
const ASSIGN = '/api/v1/device-assignments';
const END = '/api/v1/device-assignments/31/end';
const QUERY = 'page=2&pageSize=10';

const device = (changes: Partial<DeviceDetail> = {}): DeviceDetail => ({
  id: 1,
  identifier: 'COL-1001',
  label: 'Spare',
  version: 0,
  livestock: null,
  assignmentId: null,
  batteryPercent: 82,
  isLowBattery: false,
  connectivity: 'Online',
  lastReceivedAt: '2027-01-15T03:00:00Z',
  lastLocation: null,
  timeZone: 'Australia/Melbourne',
  ...changes,
});

const WORN = device({
  livestock: { id: 4, identifier: 'LV-0004', name: null },
  assignmentId: 31,
});

const ANIMALS = {
  items: [
    {
      id: 4,
      identifier: 'LV-0004',
      name: null,
      type: 'Sheep',
      paddockId: null,
      paddockName: null,
      collarIdentifier: null,
      collarStatus: 'Unassigned',
      activeAlertCount: 0,
      paddockAssignmentId: null,
    },
  ],
  page: 1,
  pageSize: 10,
  totalCount: 1,
};

async function setup({ route = 'assign', body = device() } = {}) {
  const page = await openForm(
    [
      { path: 'devices/:id', component: DeviceDetailPage },
      { path: 'devices/:id/assign', component: DeviceAssignPage },
      { path: 'devices/:id/unassign', component: DeviceUnassignPage },
    ],
    `/devices/1/${route}?${QUERY}`,
  );
  await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
  await page.answer('GET', PATH, body);
  const arrive = async (after: DeviceDetail) => {
    await page.arrive(`/devices/1?${QUERY}`);
    await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
    await page.answer('GET', PATH, after);
  };
  return { ...page, ...pickerControls(page), back: arrive };
}

describe('device assignment pages', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('AC-022.1: offers animals without a collar and assigns the reviewed one', async () => {
    page = await setup();

    const asked = page.take('GET', LIST);
    expect(asked.params).toEqual({
      collarStatus: 'Unassigned',
      sort: 'identifier',
      page: '1',
      pageSize: '10',
    });
    await asked.answer(ANIMALS);
    expect(page.text('label .detail')).toEqual(['Name unavailable', 'Sheep', 'No paddock']);
    await page.pick('LV-0004');
    await page.click('Review');
    expect(page.text('dl dd')).toEqual(['COL-1001 · Spare', 'LV-0004 · Name unavailable']);
    await page.click('Assign collar');
    await page.click('Saving…');

    const sent = page.take('POST', ASSIGN);
    expect(sent.body).toEqual({ livestockId: 4, deviceId: 1, replaceExisting: false });
    await sent.answer({ id: 31 }, 201);
    await page.back(WORN);
    expect(page.page()).toContain('Collar assigned.');
  });

  it('will not move a worn collar: it says to remove it first', async () => {
    page = await setup({ body: WORN });

    expect(page.page()).toContain('This collar is on LV-0004. To move it, remove it first.');
    expect(page.find('.panel a').getAttribute('href')).toBe(`/devices/1/unassign?${QUERY}`);
    expect(page.open('GET', LIST)).toHaveLength(0);
  });

  it('AC-022.4: confirms and ends the assignment shown', async () => {
    page = await setup({ route: 'unassign', body: WORN });

    expect(page.text('dl dd')).toEqual(['COL-1001 · Spare', 'LV-0004 · Name unavailable']);
    await page.click('Remove from animal');

    const sent = page.take('POST', END);
    expect(sent.body).toEqual({});
    await sent.answer({ id: 31 });
    await page.back(device());
    expect(page.page()).toContain('Collar removed.');
  });

  it('does not end a newer assignment after a conflict without a new look', async () => {
    page = await setup({ route: 'unassign', body: WORN });
    await page.click('Remove from animal');

    await page.answer('POST', END, { type: 'urn:pasturetrack:problem:assignment-ended' }, 409);
    await page.answer('GET', PATH, { ...WORN, assignmentId: 32 });

    expect(page.button('Remove from animal')).toBeUndefined();
    await page.click('Review again');
    await page.click('Remove from animal');
    expect(page.one('POST', '/api/v1/device-assignments/32/end')).toBeDefined();
  });

  it('says there is nothing to remove from a free collar', async () => {
    page = await setup({ route: 'unassign' });

    expect(page.page()).toContain('This collar is not on an animal.');
    expect(page.button('Remove from animal')).toBeUndefined();
  });
});

describe('DeviceDetailPage assignment actions', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it.each([
    [true, WORN, ['unassign']],
    [true, device(), ['assign']],
    [false, device(), []],
    [undefined, WORN, []],
  ])('with writes %s offers what fits the collar', async (assignmentWrites, body, actions) => {
    const page = await openForm(
      [{ path: 'devices/:id', component: DeviceDetailPage }],
      '/devices/1?page=2',
    );
    await page.answer('GET', '/api/v1/capabilities', { assignmentWrites });
    await page.answer('GET', PATH, body);

    const links = [...page.element().querySelectorAll('.collar-actions a')];
    expect(links.map((link) => link.getAttribute('href'))).toEqual(
      actions.map((action) => `/devices/1/${action}?page=2`),
    );
    page.destroy();
  });
});
