import { DeviceDetail } from '../../api/devices-api';
import { openForm } from '../../testing/form-harness';
import { DeviceDetailPage } from './device-detail-page';
import { DeviceEditPage } from './device-edit-page';

const PATH = '/api/v1/devices/1';
const QUERY = 'page=2&pageSize=10';
const CONFLICT = { type: 'urn:pasturetrack:problem:version-conflict' };

const device = (changes: Partial<DeviceDetail> = {}): DeviceDetail => ({
  id: 1,
  identifier: 'COL-1001',
  label: 'Spare',
  version: 0,
  livestock: null,
  batteryPercent: 82,
  isLowBattery: false,
  connectivity: 'Online',
  lastReceivedAt: '2027-01-15T03:00:00Z',
  lastLocation: null,
  timeZone: 'Australia/Melbourne',
  assignmentId: null,
  ...changes,
});

async function setup({ writes = true, body = device() } = {}) {
  const page = await openForm(
    [
      { path: 'devices/:id', component: DeviceDetailPage },
      { path: 'devices/:id/edit', component: DeviceEditPage },
    ],
    `/devices/1/edit?${QUERY}`,
  );
  await page.answer('GET', '/api/v1/capabilities', { livestockWrites: true, deviceWrites: writes });
  await page.answer('GET', PATH, body);
  const input = () => page.find('input[formcontrolname="label"]') as HTMLInputElement;
  const label = () => input().value;
  const sent = () => page.one('PUT', PATH).request.body as object;
  /** A save that the server refuses, followed by the read of what is saved. */
  const conflictWith = async (saved: Partial<DeviceDetail>) => {
    await page.answer('PUT', PATH, CONFLICT, 409);
    await page.answer('GET', PATH, device(saved));
  };
  return { ...page, input, label, sent, conflictWith };
}

describe('DeviceEditPage', () => {
  let page: Awaited<ReturnType<typeof setup>>;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    page.destroy();
    vi.useRealTimers();
  });

  it('AC-021.3: shows the label, and the identifier as text that cannot be changed', async () => {
    page = await setup();

    expect(page.label()).toBe('Spare');
    expect(page.text('dl dt, dl dd')).toEqual([
      'Device ID',
      'COL-1001',
      'The device ID cannot be changed.',
    ]);
    expect(page.find('a.back').getAttribute('href')).toBe(`/devices/1?${QUERY}`);
    expect(page.find('.actions a').getAttribute('href')).toBe(`/devices/1?${QUERY}`);
  });

  it('AC-021.4: offers the label alone, and says where the rest comes from', async () => {
    page = await setup();

    const fields = [...page.element().querySelectorAll('input, select, textarea, mat-select')];
    expect(fields.map((f) => f.getAttribute('formcontrolname'))).toEqual(['label']);
    expect(page.page()).toContain('come from the collar’s telemetry and cannot be edited');
  });

  it('sends only the label and the version read, once, then returns to the device', async () => {
    page = await setup();
    await page.type('label', ' North mob ');

    await page.submit();
    await page.submit();

    const request = page.one('PUT', PATH);
    expect(request.request.body).toEqual({ label: 'North mob', version: 0 });
    expect(page.input().readOnly).toBe(true);
    request.flush({ id: 1, identifier: 'COL-1001', label: 'North mob', version: 1 });
    await page.settle();

    await page.arrive(`/devices/1?${QUERY}`);
    await page.answer('GET', '/api/v1/capabilities', { deviceWrites: true });
    await page.answer('GET', PATH, device({ label: 'North mob', version: 1 }));
    expect(page.page()).toContain('Changes saved.');
    expect(page.page()).toContain('North mob');
  });

  it('sends a blank label as no label', async () => {
    page = await setup();
    await page.type('label', '   ');

    await page.submit();

    expect(page.sent()).toEqual({ label: null, version: 0 });
  });

  it('AC-021.5: refuses a label that is too long, focuses it and sends nothing', async () => {
    page = await setup();
    await page.type('label', 'n'.repeat(101));

    await page.submit();

    expect(page.text('mat-error')).toEqual(['Use at most 100 characters.']);
    expect(page.focused()).toBe(page.input());
    expect(page.open('PUT', PATH)).toHaveLength(0);
  });

  it('keeps the entries through repeated conflicts and never saves without being asked', async () => {
    page = await setup();
    await page.type('label', 'Mine');
    await page.submit();

    await page.conflictWith({ label: 'Theirs', version: 1 });

    expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Theirs', '1']));
    expect(page.label()).toBe('Mine');
    expect(page.page()).toContain('replaces the saved label shown above with yours');
    expect(page.focused()?.getAttribute('role')).toBe('alert');
    expect(page.open('PUT', PATH)).toHaveLength(0);

    // A third person saves before this user resubmits.
    await page.click('Save my label instead');
    await page.submit();
    const second = page.one('PUT', PATH);
    expect(second.request.body).toEqual({ label: 'Mine', version: 1 });
    second.flush(CONFLICT, { status: 409, statusText: 'x' });
    await page.settle();
    await page.answer('GET', PATH, device({ label: 'Third', version: 2 }));

    expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Third', '2']));
    expect(page.label()).toBe('Mine');
    expect(page.open('PUT', PATH)).toHaveLength(0);

    await page.submit();
    expect(page.sent()).toEqual({ label: 'Mine', version: 2 });
  });

  it('can take the saved values instead', async () => {
    page = await setup();
    await page.type('label', 'Mine');
    await page.submit();
    await page.conflictWith({ label: 'Theirs', version: 4 });

    await page.click('Use the saved label');

    expect(page.label()).toBe('Theirs');
    expect(page.page()).not.toContain('Someone else changed this device');
    expect(page.focused()?.getAttribute('formcontrolname')).toBe('label');
    await page.submit();
    expect(page.sent()).toEqual({ label: 'Theirs', version: 4 });
  });

  describe('recovery actions while a request is out', () => {
    const button = (label: string) => {
      const found = [...page.element().querySelectorAll('button')].find(
        (b) => b.textContent.trim() === label,
      );
      if (!found) {
        throw new Error(`No button: ${label}`);
      }
      return found;
    };
    const unavailable = (label: string) => button(label).getAttribute('aria-disabled') === 'true';

    /** A conflict, then "Save my label instead" with its answer still to come. */
    const resubmitting = async () => {
      page = await setup();
      await page.type('label', 'Mine');
      await page.submit();
      await page.conflictWith({ label: 'Theirs', version: 1 });
      await page.submit();
    };

    it('cannot reset the form to the saved values, by pointer or keyboard', async () => {
      await resubmitting();
      expect(unavailable('Use the saved label')).toBe(true);

      // A pointer, then the focused button activated as Enter or Space would.
      button('Use the saved label').click();
      button('Use the saved label').focus();
      button('Use the saved label').click();
      await page.settle();

      expect(page.label()).toBe('Mine');
      expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Theirs']));
    });

    it('is refused by the handlers themselves, whatever the buttons look like', async () => {
      await resubmitting();
      const component = page.component() as { useSaved(): void; readSaved(): void };

      component.useSaved();
      component.readSaved();
      await page.settle();

      expect(page.label()).toBe('Mine');
      expect(page.open('GET', PATH)).toHaveLength(0);
      expect(page.open('PUT', PATH)).toHaveLength(1);
    });

    it('keeps the submitted draft when the answer is lost, then offers the choice again', async () => {
      await resubmitting();
      button('Use the saved label').click();

      await page.lose('PUT', PATH);

      expect(page.label()).toBe('Mine');
      expect(page.page()).toContain('may already have been saved');
      // The panel must not contradict that, or call what it read before the attempt "now".
      expect(page.page()).not.toContain('Your changes have not been saved');
      expect(page.page()).not.toContain('what is saved now');
      expect(page.page()).toContain('before your last attempt');
      expect(unavailable('Use the saved label')).toBe(false);
      await page.submit();
      expect(page.sent()).toEqual({ label: 'Mine', version: 1 });
    });

    it('offers the choice again after the save is refused', async () => {
      await resubmitting();

      await page.answer('PUT', PATH, {}, 500);
      await page.click('Use the saved label');

      expect(page.label()).toBe('Theirs');
    });

    it('offers the choice again after another conflict has been read', async () => {
      await resubmitting();

      await page.answer('PUT', PATH, CONFLICT, 409);
      expect(unavailable('Use the saved label')).toBe(true);
      await page.answer('GET', PATH, device({ label: 'Third', version: 2 }));

      expect(unavailable('Use the saved label')).toBe(false);
    });

    it('reads the saved values only once however often it is asked', async () => {
      page = await setup();
      await page.submit();
      await page.answer('PUT', PATH, CONFLICT, 409);
      await page.lose('GET', PATH);

      await page.click('Show the saved label');
      button('Show the saved label').click();
      button('Show the saved label').click();
      await page.submit();

      expect(unavailable('Show the saved label')).toBe(true);
      // Matching a request takes it off the list, so it is answered through what was found.
      const reads = page.open('GET', PATH);
      expect(reads).toHaveLength(1);
      expect(page.open('PUT', PATH)).toHaveLength(0);
      reads[0].error(new ProgressEvent('error'));
      await page.settle();
      expect(unavailable('Show the saved label')).toBe(false);
    });

    it('cannot read the saved values while a resubmission is out', async () => {
      page = await setup();
      await page.submit();
      await page.answer('PUT', PATH, CONFLICT, 409);
      await page.lose('GET', PATH);
      await page.submit();

      expect(unavailable('Show the saved label')).toBe(true);
      button('Show the saved label').click();
      await page.settle();

      expect(page.open('GET', PATH)).toHaveLength(0);

      // Lost: the next read is after that attempt, so what it shows is current again.
      await page.lose('PUT', PATH);
      expect(page.page()).toContain('Your last attempt may have been saved');
      await page.click('Show the saved label');
      await page.answer('GET', PATH, device({ label: 'Theirs', version: 1 }));
      expect(page.page()).toContain('This is what is saved now');
    });
  });

  it('keeps the old version while the saved values cannot be read', async () => {
    page = await setup();
    await page.type('label', 'Mine');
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

    await page.click('Show the saved label');
    await page.answer('GET', PATH, device({ label: 'Theirs', version: 3 }));

    expect(page.text('dl dd')).toEqual(expect.arrayContaining(['Theirs', '3']));
  });

  it('after a lost response, shows that the earlier attempt was saved', async () => {
    page = await setup();
    await page.type('label', 'Mine');
    await page.submit();
    await page.lose('PUT', PATH);

    expect(page.page()).toContain('it may already have been saved');
    expect(page.page()).not.toContain('Nothing was saved');
    expect(page.label()).toBe('Mine');
    expect(page.open('PUT', PATH)).toHaveLength(0);

    await page.submit();
    await page.conflictWith({ label: 'Mine', version: 1 });

    expect(page.page()).toContain('The saved label is the same as yours.');
  });

  it.each([
    [503, { type: 'urn:pasturetrack:problem:database-busy' }, 'busy. Nothing was saved.'],
    [500, {}, 'may already have been saved'],
    [400, { errors: { label: ['Too long.'] } }, 'Too long.'],
  ])('recovers from a %i and keeps the entries', async (status, body, message) => {
    page = await setup();
    await page.type('label', 'Mine');
    await page.submit();

    await page.answer('PUT', PATH, body, status);

    expect(page.page()).toContain(message);
    expect(page.label()).toBe('Mine');
    await page.type('label', 'Mine again');
    await page.submit();
    expect(page.sent()).toMatchObject({ label: 'Mine again', version: 0 });
  });

  it('replaces the form when saving finds no such device', async () => {
    page = await setup();
    await page.submit();

    await page.answer('PUT', PATH, {}, 404);

    expect(page.page()).toContain('This device could not be found.');
    expect(page.element().querySelector('form')).toBeNull();
    expect(page.find('.panel a').getAttribute('href')).toBe(`/devices?${QUERY}`);
  });

  it('gives no form where the server refuses changes', async () => {
    page = await setup({ writes: false });

    expect(page.page()).toContain('Editing devices is not available on this server.');
    expect(page.element().querySelector('form')).toBeNull();
  });

  it('drops a pending save when the page is left', async () => {
    page = await setup();
    await page.submit();
    const pending = page.one('PUT', PATH);

    await page.go('/devices/1');

    expect(pending.cancelled).toBe(true);
  });

  it('drops a pending save and its state when another device is opened', async () => {
    page = await setup();
    await page.type('label', 'Mine');
    await page.submit();
    const pending = page.one('PUT', PATH);

    await page.go('/devices/2/edit');
    await page.answer('GET', '/api/v1/devices/2', device({ id: 2, label: 'Other', version: 7 }));

    expect(pending.cancelled).toBe(true);
    expect(page.label()).toBe('Other');
    expect(page.text('button')).toContain('Save changes');
    await page.submit();
    expect(page.one('PUT', '/api/v1/devices/2').request.body).toMatchObject({ version: 7 });
  });

  it('can retry a load that failed', async () => {
    page = await setup();
    await page.go('/devices/2/edit');
    await page.lose('GET', '/api/v1/devices/2');

    await page.click('Retry');
    await page.answer('GET', '/api/v1/devices/2', device({ id: 2, label: 'Other' }));

    expect(page.label()).toBe('Other');
  });
});
