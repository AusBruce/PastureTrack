import { openForm } from '../../testing/form-harness';
import { LivestockDetailPage } from './livestock-detail-page';
import { LivestockRegisterPage } from './livestock-register-page';

const PATH = '/api/v1/livestock';
const QUERY = 'search=LV&type=Cattle&sort=-name&page=2';
const DUPLICATE = {
  type: 'urn:pasturetrack:problem:duplicate-identifier',
  errors: { identifier: ['This animal ID is already in use.'] },
};
const CREATED = { id: 533, identifier: 'LV-0600', name: 'Clover', type: 'Cattle', version: 0 };

const ANIMAL = {
  archivedAt: null,
  timeZone: 'Australia/Melbourne',
  paddock: null,
  collar: null,
  lastLocation: null,
  activeAlerts: [],
};

async function setup({ writes = true } = {}) {
  const page = await openForm(
    [
      { path: 'livestock/new', component: LivestockRegisterPage },
      { path: 'livestock/:id', component: LivestockDetailPage },
    ],
    `/livestock/new?${QUERY}`,
  );
  await page.answer('GET', '/api/v1/capabilities', { livestockWrites: writes });
  const fill = async (identifier = ' lv-0600 ', name = ' Clover ') => {
    await page.type('identifier', identifier);
    await page.type('name', name);
    await page.choose('Cattle');
  };
  const value = (field: string) =>
    (page.find(`input[formcontrolname="${field}"]`) as HTMLInputElement).value;
  return { ...page, fill, value };
}

describe('LivestockRegisterPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('offers no form where the server refuses changes', async () => {
    page = await setup({ writes: false });

    expect(page.page()).toContain('Registering animals is not available on this server.');
    expect(page.element().querySelector('form')).toBeNull();
  });

  it('AC-019.4: says what is wrong with each field, focuses the first and sends nothing', async () => {
    page = await setup();

    await page.submit();

    expect(page.text('mat-error')).toEqual(['Enter an animal ID.', 'Choose a type.']);
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('identifier');
    expect(page.open('POST', PATH)).toHaveLength(0);
  });

  it.each([
    ['   ', '', 'Enter an animal ID.'],
    ['a'.repeat(51), '', 'Use at most 50 characters.'],
    ['LV-1', 'n'.repeat(101), 'Use at most 100 characters.'],
  ])('AC-019.4: refuses "%s" and a name of that length', async (identifier, name, message) => {
    page = await setup();
    await page.fill(identifier, name);

    await page.submit();

    expect(page.text('mat-error')).toContain(message);
    expect(page.open('POST', PATH)).toHaveLength(0);
  });

  it('accepts the limits once outer spaces are removed', async () => {
    page = await setup();
    await page.fill(` ${'a'.repeat(50)} `, ` ${'n'.repeat(100)} `);

    await page.submit();

    expect(page.open('POST', PATH)).toHaveLength(1);
  });

  it('AC-019.1: sends trimmed values once, then opens the animal and keeps the list query', async () => {
    page = await setup();
    await page.fill();

    await page.submit();
    await page.submit();
    page.find('button[type="submit"]').click();
    await page.settle();

    const request = page.one('POST', PATH);
    expect(request.request.body).toEqual({ identifier: 'lv-0600', type: 'Cattle', name: 'Clover' });
    expect(page.page()).toContain('Saving…');

    request.flush(CREATED, { status: 201, statusText: 'Created' });
    await page.settle();

    await page.arrive(`/livestock/533?${QUERY}`);
    await page.answer('GET', '/api/v1/livestock/533', { ...ANIMAL, ...CREATED });
    await page.answer('GET', '/api/v1/capabilities', { livestockWrites: true });
    expect(page.page()).toContain('Animal registered.');
  });

  it('sends a blank name as no name', async () => {
    page = await setup();
    await page.fill('LV-0600', '   ');

    await page.submit();

    expect(page.one('POST', PATH).request.body).toMatchObject({ name: null });
  });

  it('AC-019.2: marks a duplicate on the field, keeps the entries and can send again', async () => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.answer('POST', PATH, DUPLICATE, 409);

    expect(page.text('mat-error')).toEqual(['This animal ID is already in use.']);
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('identifier');
    expect(page.value('identifier')).toBe(' lv-0600 ');
    expect(page.value('name')).toBe(' Clover ');

    await page.type('identifier', 'LV-0601');
    expect(page.text('mat-error')).toEqual([]);
    await page.submit();

    expect(page.one('POST', PATH).request.body).toMatchObject({ identifier: 'LV-0601' });
  });

  it('does not repeat or deny a registration whose answer was lost', async () => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.lose('POST', PATH);
    await vi.advanceTimersByTimeAsync(60_000);

    expect(page.open('POST', PATH)).toHaveLength(0);
    expect(page.page()).toContain('this animal may already have been saved');
    expect(page.page()).not.toContain('Nothing was saved');
    expect(page.value('identifier')).toBe(' lv-0600 ');
    expect(page.value('name')).toBe(' Clover ');
    expect(page.focused()?.getAttribute('role')).toBe('alert');

    // The user tries again, and is told where to look.
    await page.submit();
    await page.answer('POST', PATH, DUPLICATE, 409);

    expect(page.page()).toContain('it may already be saved');
    expect(page.find('a[href="/livestock?search=lv-0600"]').textContent).toContain(
      'Find lv-0600 in the livestock list',
    );
  });

  it.each([
    [503, { type: 'urn:pasturetrack:problem:database-busy' }, 'busy. Nothing was saved.'],
    [405, {}, 'not available on this server'],
    [500, {}, 'may already have been saved'],
  ])('recovers from a %i and keeps the entries', async (status, body, message) => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.answer('POST', PATH, body, status);

    expect(page.page()).toContain(message);
    expect(page.value('name')).toBe(' Clover ');
    await page.submit();
    expect(page.open('POST', PATH)).toHaveLength(1);
  });

  it('drops the request when the page is left while saving', async () => {
    page = await setup();
    await page.fill();
    await page.submit();
    const pending = page.one('POST', PATH);

    await page.go('/livestock/7');

    expect(pending.cancelled).toBe(true);
    expect(page.url()).toBe('/livestock/7');
  });

  it('holds the type while saving, and releases it with any message about it', async () => {
    page = await setup();
    await page.fill();
    await page.submit();
    const select = () => page.find('mat-select');

    expect(select().getAttribute('aria-disabled')).toBe('true');

    await page.answer('POST', PATH, { errors: { type: ['Not that type.'] } }, 400);

    expect(select().getAttribute('aria-disabled')).toBe('false');
    expect(page.text('mat-error')).toEqual(['Not that type.']);
  });

  it('goes back to the list as it was', async () => {
    page = await setup();

    expect(page.find('a.back').getAttribute('href')).toBe(`/livestock?${QUERY}`);
    expect(page.text('a')).toContain('Cancel');
  });
});
