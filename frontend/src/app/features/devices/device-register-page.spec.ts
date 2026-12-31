import { openForm } from '../../testing/form-harness';
import { DeviceDetailPage } from './device-detail-page';
import { DeviceRegisterPage } from './device-register-page';

const PATH = '/api/v1/devices';
const QUERY = 'page=2&pageSize=10';
const DUPLICATE = {
  type: 'urn:pasturetrack:problem:duplicate-identifier',
  errors: { identifier: ['This device ID is already in use.'] },
  existingDeviceId: 17,
};
const CREATED = { id: 511, identifier: 'col-2001', label: 'Red strap', version: 0 };

async function setup({ writes = true } = {}) {
  const page = await openForm(
    [
      { path: 'devices/new', component: DeviceRegisterPage },
      { path: 'devices/:id', component: DeviceDetailPage },
    ],
    `/devices/new?${QUERY}`,
  );
  await page.answer('GET', '/api/v1/capabilities', { livestockWrites: true, deviceWrites: writes });
  const fill = async (identifier = ' col-2001 ', label = ' Red strap ') => {
    await page.type('identifier', identifier);
    await page.type('label', label);
  };
  const input = (field: string) =>
    page.find(`input[formcontrolname="${field}"]`) as HTMLInputElement;
  return { ...page, fill, input, value: (field: string) => input(field).value };
}

describe('DeviceRegisterPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('offers no form where the server refuses changes to devices', async () => {
    page = await setup({ writes: false });

    expect(page.page()).toContain('Registering devices is not available on this server.');
    expect(page.element().querySelector('form')).toBeNull();
  });

  it('AC-021.4: asks only for an ID and a label, and says why', async () => {
    page = await setup();

    const fields = [...page.element().querySelectorAll('input, select, textarea, mat-select')];
    expect(fields.map((f) => f.getAttribute('formcontrolname'))).toEqual(['identifier', 'label']);
    expect(page.page()).toContain('Cannot be changed after registration.');
    expect(page.page()).toContain('come from the collar’s telemetry and cannot be edited');
  });

  it('AC-021.5: says what is wrong, focuses it and sends nothing', async () => {
    page = await setup();

    await page.submit();

    expect(page.text('mat-error')).toEqual(['Enter a device ID.']);
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('identifier');
    expect(page.open('POST', PATH)).toHaveLength(0);
  });

  it.each([
    ['   ', '', 'Enter a device ID.'],
    ['a'.repeat(51), '', 'Use at most 50 characters.'],
    ['COL-1', 'n'.repeat(101), 'Use at most 100 characters.'],
  ])('AC-021.5: refuses "%s" and a label of that length', async (identifier, label, message) => {
    page = await setup();
    await page.fill(identifier, label);

    await page.submit();

    expect(page.text('mat-error')).toEqual([message]);
    expect(page.open('POST', PATH)).toHaveLength(0);
  });

  it('accepts the limits once outer spaces are removed', async () => {
    page = await setup();
    await page.fill(` ${'a'.repeat(50)} `, ` ${'n'.repeat(100)} `);

    await page.submit();

    expect(page.open('POST', PATH)).toHaveLength(1);
  });

  it('AC-021.1: sends trimmed values once, then opens the device and keeps the list page', async () => {
    page = await setup();
    await page.fill();

    await page.submit();
    await page.submit();
    page.find('button[type="submit"]').click();
    await page.settle();

    const request = page.one('POST', PATH);
    expect(request.request.body).toEqual({ identifier: 'col-2001', label: 'Red strap' });
    expect(page.page()).toContain('Saving…');
    expect(page.input('identifier').readOnly).toBe(true);
    expect(page.input('label').readOnly).toBe(true);

    request.flush(CREATED, { status: 201, statusText: 'Created' });
    await page.settle();

    await page.arrive(`/devices/511?${QUERY}`);
    await page.answer('GET', '/api/v1/capabilities', { deviceWrites: true });
    await page.answer('GET', '/api/v1/devices/511', {
      ...CREATED,
      livestock: null,
      batteryPercent: null,
      isLowBattery: false,
      connectivity: 'AwaitingFirstSignal',
      lastReceivedAt: null,
      lastLocation: null,
      timeZone: 'Australia/Melbourne',
    });
    expect(page.page()).toContain('Device registered.');
    expect(page.page()).toContain('Awaiting first signal');
  });

  it('sends a blank label as no label', async () => {
    page = await setup();
    await page.fill('COL-2001', '   ');

    await page.submit();

    expect(page.one('POST', PATH).request.body).toEqual({ identifier: 'COL-2001', label: null });
  });

  it('AC-021.2: marks a duplicate, links to the device that has the ID and can send again', async () => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.answer('POST', PATH, DUPLICATE, 409);

    expect(page.text('mat-error')).toEqual(['This device ID is already in use.']);
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('identifier');
    expect(page.value('identifier')).toBe(' col-2001 ');
    expect(page.value('label')).toBe(' Red strap ');
    expect(page.find('.problem a').getAttribute('href')).toBe(`/devices/17?${QUERY}`);

    await page.type('identifier', 'COL-2002');
    expect(page.text('mat-error')).toEqual([]);
    await page.submit();

    expect(page.one('POST', PATH).request.body).toMatchObject({ identifier: 'COL-2002' });
  });

  it('leads to the list when the server does not say which device has the ID', async () => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.answer('POST', PATH, { ...DUPLICATE, existingDeviceId: null }, 409);

    expect(page.find('.problem a').getAttribute('href')).toBe(`/devices?${QUERY}`);
  });

  it('does not repeat or deny a registration whose answer was lost', async () => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.lose('POST', PATH);
    await vi.advanceTimersByTimeAsync(60_000);

    expect(page.open('POST', PATH)).toHaveLength(0);
    expect(page.page()).toContain('this device may already have been saved');
    expect(page.page()).not.toContain('Nothing was saved');
    expect(page.value('identifier')).toBe(' col-2001 ');
    expect(page.value('label')).toBe(' Red strap ');
    expect(page.input('label').readOnly).toBe(false);
    expect(page.focused()?.getAttribute('role')).toBe('alert');

    // The user tries again, and is led to what was saved.
    await page.submit();
    await page.answer('POST', PATH, DUPLICATE, 409);

    expect(page.page()).toContain('it may already be saved');
    expect(page.find('.problem a').textContent).toContain('View the device that has this ID');
  });

  it.each([
    [503, { type: 'urn:pasturetrack:problem:database-busy' }, 'busy. Nothing was saved.'],
    [503, {}, 'may already have been saved'],
    [409, { type: 'urn:pasturetrack:problem:farm-missing' }, 'no farm to register devices on'],
    [405, {}, 'not available on this server'],
    [500, {}, 'may already have been saved'],
  ])('recovers from a %i and keeps the entries', async (status, body, message) => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.answer('POST', PATH, body, status);

    expect(page.page()).toContain(message);
    expect(page.value('label')).toBe(' Red strap ');
    await page.submit();
    expect(page.open('POST', PATH)).toHaveLength(1);
  });

  it('puts the words of the server beside the field', async () => {
    page = await setup();
    await page.fill();
    await page.submit();

    await page.answer('POST', PATH, { errors: { label: ['Not that label.'] } }, 400);

    expect(page.text('mat-error')).toEqual(['Not that label.']);
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('label');
  });

  it('drops the request when the page is left while saving', async () => {
    page = await setup();
    await page.fill();
    await page.submit();
    const pending = page.one('POST', PATH);

    await page.go('/devices/7');

    expect(pending.cancelled).toBe(true);
    expect(page.url()).toBe('/devices/7');
  });

  it('can ask again whether devices can be registered', async () => {
    page = await openForm(
      [{ path: 'devices/new', component: DeviceRegisterPage }],
      '/devices/new',
    ).then((opened) => ({ ...opened, ...({} as Pick<typeof page, 'fill' | 'input' | 'value'>) }));
    await page.lose('GET', '/api/v1/capabilities');
    expect(page.page()).toContain('could not be asked');

    await page.click('Retry');
    await page.answer('GET', '/api/v1/capabilities', { deviceWrites: true });

    expect(page.element().querySelector('form')).not.toBeNull();
  });

  it('goes back to the list as it was', async () => {
    page = await setup();

    expect(page.find('a.back').getAttribute('href')).toBe(`/devices?${QUERY}`);
    expect(page.find('.actions a').getAttribute('href')).toBe(`/devices?${QUERY}`);
  });
});
