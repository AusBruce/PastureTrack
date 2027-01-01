import { LivestockDetail } from '../../api/livestock-api';
import { openForm } from '../../testing/form-harness';
import { LivestockCollarRemovePage } from './livestock-collar-remove-page';
import { LivestockDetailPage } from './livestock-detail-page';

const PATH = '/api/v1/livestock/1';
const COMMAND = '/api/v1/device-assignments/31/end';

const animal = (changes: Partial<LivestockDetail> = {}): LivestockDetail => ({
  id: 1,
  identifier: 'LV-0001',
  name: 'Willow 1',
  type: 'Cattle',
  archivedAt: null,
  version: 0,
  timeZone: 'Australia/Melbourne',
  paddock: null,
  collar: {
    id: 7,
    identifier: 'COL-1001',
    label: 'Red strap',
    status: 'Online',
    batteryPercent: 78,
    lastReceivedAt: null,
    assignmentId: 31,
  },
  lastLocation: null,
  activeAlerts: [],
  ...changes,
});

async function setup(body = animal()) {
  const page = await openForm(
    [
      { path: 'livestock/:id', component: LivestockDetailPage },
      { path: 'livestock/:id/collar/remove', component: LivestockCollarRemovePage },
    ],
    '/livestock/1/collar/remove',
  );
  await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
  await page.answer('GET', PATH, body);
  return page;
}

describe('LivestockCollarRemovePage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('AC-022.4: says what removal does, then ends the assignment shown, once', async () => {
    page = await setup();

    expect(page.text('dl dd')).toEqual(['LV-0001 · Willow 1', 'COL-1001 · Red strap']);
    expect(page.text('li')).toEqual([
      'Monitoring of this animal stops.',
      'Its last location is marked stale.',
      'Assignment history is kept. Alerts are not changed.',
    ]);
    await page.click('Remove collar');
    await page.click('Removing…');

    await page.answer('POST', COMMAND, { id: 31 });
    await page.arrive('/livestock/1');
    await page.answer('GET', '/api/v1/capabilities', { assignmentWrites: true });
    await page.answer('GET', PATH, animal({ collar: null }));
    expect(page.page()).toContain('Collar removed.');
  });

  it('offers nothing more until the user has seen what is there after a failure', async () => {
    page = await setup();
    await page.click('Remove collar');

    await page.answer('POST', COMMAND, { type: 'urn:pasturetrack:problem:assignment-ended' }, 409);

    expect(page.page()).toContain('had already been removed');
    expect(page.page()).not.toContain('Removing');
    expect(page.element().querySelectorAll('button')).toHaveLength(2);
    await page.answer('GET', PATH, animal({ collar: null }));
    await page.click('Review again');
    expect(page.page()).toContain('This animal has no collar.');
  });

  it('recognises a removal whose answer was lost', async () => {
    page = await setup();
    await page.click('Remove collar');

    await page.lose('POST', COMMAND);
    await page.answer('GET', PATH, animal({ collar: null }));

    expect(page.page()).toContain('the change appears to have been saved');
    expect(page.open('POST', COMMAND)).toHaveLength(0);
  });

  it('can be tried again after a busy answer, by asking again', async () => {
    page = await setup();
    await page.click('Remove collar');
    await page.answer('POST', COMMAND, { type: 'urn:pasturetrack:problem:database-busy' }, 503);
    await page.answer('GET', PATH, animal());

    await page.click('Review again');
    await page.click('Remove collar');

    expect(page.one('POST', COMMAND).request.body).toEqual({});
  });
});

describe('LivestockDetailPage collar actions', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it.each([
    [true, animal(), ['replace', 'remove']],
    [true, animal({ collar: null }), ['assign']],
    [true, animal({ collar: null, archivedAt: '2027-01-01T00:00:00Z' }), []],
    // A server that does not mention assignments does not accept them.
    [undefined, animal(), []],
  ])('with writes %s offers what fits the animal', async (assignmentWrites, body, actions) => {
    const page = await openForm(
      [{ path: 'livestock/:id', component: LivestockDetailPage }],
      '/livestock/1?page=2',
    );
    await page.answer('GET', '/api/v1/capabilities', { assignmentWrites });
    await page.answer('GET', PATH, body);

    const links = [...page.element().querySelectorAll('.collar-actions a')];
    expect(links.map((link) => link.getAttribute('href'))).toEqual(
      actions.map((action) => `/livestock/1/collar/${action}?page=2`),
    );
    page.destroy();
  });
});
