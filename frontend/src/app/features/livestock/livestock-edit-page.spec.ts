import { LivestockDetail } from '../../api/livestock-api';
import { openForm } from '../../testing/form-harness';
import { LivestockDetailPage } from './livestock-detail-page';
import { LivestockEditPage } from './livestock-edit-page';

const PATH = '/api/v1/livestock/1';
const QUERY = 'search=LV&collarStatus=Online&sort=-name&page=2&pageSize=10';
const CONFLICT = { type: 'urn:pasturetrack:problem:version-conflict' };

const animal = (changes: Partial<LivestockDetail> = {}): LivestockDetail => ({
  id: 1,
  identifier: 'LV-0001',
  name: 'Bella',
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

async function setup({ writes = true, body = animal() } = {}) {
  const page = await openForm(
    [
      { path: 'livestock/:id', component: LivestockDetailPage },
      { path: 'livestock/:id/edit', component: LivestockEditPage },
    ],
    `/livestock/1/edit?${QUERY}`,
  );
  await page.answer('GET', '/api/v1/capabilities', { livestockWrites: writes });
  await page.answer('GET', PATH, body);
  const name = () => (page.find('input[formcontrolname="name"]') as HTMLInputElement).value;
  const sent = () => page.one('PUT', PATH).request.body as object;
  /** A save that the server refuses, followed by the read of what is saved. */
  const conflictWith = async (saved: Partial<LivestockDetail>) => {
    await page.answer('PUT', PATH, CONFLICT, 409);
    await page.answer('GET', PATH, animal(saved));
  };
  return { ...page, name, sent, conflictWith };
}

describe('LivestockEditPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('AC-019.3: shows the values, and the identifier as text that cannot be changed', async () => {
    page = await setup();

    expect(page.name()).toBe('Bella');
    expect(page.text('mat-select')).toEqual(['Cattle']);
    expect(page.text('dl dt, dl dd')).toEqual([
      'Animal ID',
      'LV-0001',
      'The animal ID cannot be changed.',
    ]);
    expect(page.element().querySelector('input[formcontrolname="identifier"]')).toBeNull();
    expect(page.find('a.back').getAttribute('href')).toBe(`/livestock/1?${QUERY}`);
  });

  it('saves name and type with the version read, then returns to the animal', async () => {
    page = await setup();
    await page.type('name', '  ');
    await page.choose('Sheep');

    await page.submit();
    await page.submit();

    const request = page.one('PUT', PATH);
    expect(request.request.body).toEqual({ type: 'Sheep', name: null, version: 0 });
    request.flush({ ...animal(), name: null, type: 'Sheep', version: 1 });
    await page.settle();

    await page.arrive(`/livestock/1?${QUERY}`);
    await page.answer('GET', '/api/v1/capabilities', { livestockWrites: true });
    await page.answer('GET', PATH, animal({ name: null, type: 'Sheep', version: 1 }));
    expect(page.page()).toContain('Changes saved.');
  });

  it('keeps the entries through repeated conflicts and never saves without being asked', async () => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();

    await page.conflictWith({ name: 'Theirs', type: 'Sheep', version: 1 });

    expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Theirs', 'Sheep', '1']));
    expect(page.name()).toBe('Mine');
    expect(page.page()).toContain('replaces the saved name and type shown above with yours');
    expect(page.focused()?.getAttribute('role')).toBe('alert');
    expect(page.open('PUT', PATH)).toHaveLength(0);

    // A third person saves before this user resubmits.
    await page.click('Save my changes instead');
    await page.submit();
    const second = page.one('PUT', PATH);
    expect(second.request.body).toEqual({ type: 'Cattle', name: 'Mine', version: 1 });
    second.flush(CONFLICT, { status: 409, statusText: 'x' });
    await page.settle();
    await page.answer('GET', PATH, animal({ name: 'Third', version: 2 }));

    expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Third', 'Cattle', '2']));
    expect(page.name()).toBe('Mine');
    expect(page.open('PUT', PATH)).toHaveLength(0);

    await page.submit();
    expect(page.sent()).toEqual({ type: 'Cattle', name: 'Mine', version: 2 });
  });

  it('holds the type while saving, and releases it with any message about it', async () => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();
    const select = () => page.find('mat-select');

    expect(select().getAttribute('aria-disabled')).toBe('true');

    await page.answer('PUT', PATH, { errors: { type: ['Not that type.'] } }, 400);

    expect(select().getAttribute('aria-disabled')).toBe('false');
    expect(page.text('mat-error')).toEqual(['Not that type.']);
  });

  it('can take the saved values instead', async () => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();
    await page.conflictWith({ name: 'Theirs', type: 'Sheep', version: 4 });

    await page.click('Use the saved values');

    expect(page.name()).toBe('Theirs');
    expect(page.text('mat-select')).toEqual(['Sheep']);
    expect(page.page()).not.toContain('Someone else changed this animal');
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('name');
    await page.submit();
    expect(page.sent()).toEqual({ type: 'Sheep', name: 'Theirs', version: 4 });
  });

  it('keeps the old version while the saved values cannot be read', async () => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();
    await page.answer('PUT', PATH, CONFLICT, 409);
    await page.lose('GET', PATH);

    expect(page.page()).toContain('what is saved now could not be read');
    expect(page.text('button')).toContain('Save changes');
    await page.submit();
    expect(page.sent()).toMatchObject({ version: 0 });
  });

  it('can read the saved values again', async () => {
    page = await setup();
    await page.submit();
    await page.answer('PUT', PATH, CONFLICT, 409);
    await page.lose('GET', PATH);

    await page.click('Show the saved values');
    await page.answer('GET', PATH, animal({ name: 'Theirs', version: 3 }));

    expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Theirs', '3']));
  });

  it('after a lost response, shows that the earlier attempt was saved', async () => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();
    await page.lose('PUT', PATH);

    expect(page.page()).toContain('it may already have been saved');
    expect(page.page()).not.toContain('Nothing was saved');
    expect(page.name()).toBe('Mine');
    expect(page.open('PUT', PATH)).toHaveLength(0);

    await page.submit();
    await page.conflictWith({ name: 'Mine', version: 1 });

    expect(page.page()).toContain('The saved values are the same as yours.');
  });

  it.each([
    [503, { type: 'urn:pasturetrack:problem:database-busy' }, 'busy. Nothing was saved.'],
    [500, {}, 'may already have been saved'],
    [400, { errors: { name: ['Too long.'] } }, 'Too long.'],
  ])('recovers from a %i and keeps the entries', async (status, body, message) => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();

    await page.answer('PUT', PATH, body, status);

    expect(page.page()).toContain(message);
    expect(page.name()).toBe('Mine');
    await page.type('name', 'Mine again');
    await page.submit();
    expect(page.sent()).toMatchObject({ name: 'Mine again', version: 0 });
  });

  it.each([
    [409, { type: 'urn:pasturetrack:problem:livestock-archived' }, 'This animal is archived'],
    [404, {}, 'This animal could not be found.'],
  ])('replaces the form when saving finds a %i', async (status, body, message) => {
    page = await setup();
    await page.submit();

    await page.answer('PUT', PATH, body, status);

    expect(page.page()).toContain(message);
    expect(page.element().querySelector('form')).toBeNull();
  });

  it('gives no form for an archived animal', async () => {
    page = await setup({ body: animal({ archivedAt: '2027-01-01T00:00:00Z' }) });

    expect(page.page()).toContain('This animal is archived, so it cannot be edited.');
    expect(page.element().querySelector('form')).toBeNull();
  });

  it('gives no form where the server refuses changes', async () => {
    page = await setup({ writes: false });

    expect(page.page()).toContain('Editing animals is not available on this server.');
    expect(page.element().querySelector('form')).toBeNull();
  });

  it('drops a pending save and its state when another animal is opened', async () => {
    page = await setup();
    await page.type('name', 'Mine');
    await page.submit();
    const pending = page.one('PUT', PATH);

    await page.go('/livestock/2/edit');
    await page.answer('GET', '/api/v1/livestock/2', animal({ id: 2, name: 'Other', version: 7 }));

    expect(pending.cancelled).toBe(true);
    expect(page.name()).toBe('Other');
    expect(page.text('button')).toContain('Save changes');
    await page.submit();
    expect(page.one('PUT', '/api/v1/livestock/2').request.body).toMatchObject({ version: 7 });
  });

  it('can retry a load that failed', async () => {
    page = await setup();
    await page.go('/livestock/2/edit');
    await page.lose('GET', '/api/v1/livestock/2');

    await page.click('Retry');
    await page.answer('GET', '/api/v1/livestock/2', animal({ id: 2, name: 'Other' }));

    expect(page.name()).toBe('Other');
  });
});
