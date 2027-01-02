import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { vi } from 'vitest';
import { Thresholds } from '../../api/settings-api';
import { unsavedChangesGuard } from '../../shared/unsaved-changes';
import { openForm } from '../../testing/form-harness';
import { SettingsPage } from './settings-page';

const settings = (changes: Partial<Thresholds> = {}): Thresholds => ({
  lowBatteryPercent: 20,
  offlineMinutes: 15,
  version: 0,
  lowBatteryRange: { minimum: 1, maximum: 99, default: 20 },
  offlineRange: { minimum: 1, maximum: 1440, default: 15 },
  ...changes,
});

const PATH = '/api/v1/settings/thresholds';

const flat = (node: Node) => (node.textContent ?? '').replace(/\s+/g, ' ').trim();

describe('SettingsPage', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    TestBed.inject(MatDialog).closeAll();
  });

  async function setup({ writable = true } = {}) {
    const page = await openForm(
      [
        { path: 'settings', component: SettingsPage, canDeactivate: [unsavedChangesGuard] },
        { path: 'elsewhere', children: [] },
      ],
      '/settings',
    );
    page.one('GET', '/api/v1/capabilities').flush({ settingsWrites: writable });
    page.one('GET', PATH).flush(settings());
    await page.settle();
    const input = (name: string) => page.find(`#${name}`) as HTMLInputElement;
    const enter = async (name: string, value: string) => {
      input(name).value = value;
      input(name).dispatchEvent(new Event('input'));
      input(name).dispatchEvent(new Event('blur'));
      await page.settle();
    };
    const save = async () => {
      page.find('form').dispatchEvent(new Event('submit'));
      await page.settle();
    };
    const values = () => [input('lowBatteryPercent').value, input('offlineMinutes').value];
    const errors = () => [...page.element().querySelectorAll('mat-error')].map(flat);
    return { ...page, input, enter, save, values, errors };
  }

  it('AC-017.1 shows the thresholds with their units and defaults', async () => {
    const { values, element } = await setup();

    expect(values()).toEqual(['20', '15']);
    expect(element().textContent).toContain('Low battery threshold (%)');
    expect(element().textContent).toContain('Offline after (minutes)');
    expect(element().textContent).toContain('Default 15 minutes.');
  });

  it.each([
    ['lowBatteryPercent', '0', 'Use a whole number from 1 to 99.'],
    ['lowBatteryPercent', '100', 'Use a whole number from 1 to 99.'],
    ['lowBatteryPercent', '20.5', 'Use a whole number from 1 to 99.'],
    ['lowBatteryPercent', '', 'Enter a whole number from 1 to 99.'],
    ['offlineMinutes', '1441', 'Use a whole number from 1 to 1440.'],
  ])('AC-017.2 refuses %s = "%s" without sending it', async (field, value, message) => {
    const { enter, save, errors, open, input } = await setup();

    await enter(field, value);
    await save();

    expect(errors()).toEqual([message]);
    expect(open('PUT', PATH)).toHaveLength(0);
    expect(document.activeElement).toBe(input(field));
  });

  it('saves once with the version it was shown, and keeps the next version', async () => {
    const { enter, save, one, open, settle, element } = await setup();
    await enter('lowBatteryPercent', '30');

    await save();
    await save();
    const put = one('PUT', PATH);
    expect(put.request.body).toEqual({ lowBatteryPercent: 30, offlineMinutes: 15, version: 0 });
    put.flush(settings({ lowBatteryPercent: 30, version: 1 }));
    await settle();

    expect(element().textContent).toContain('Thresholds saved.');
    await enter('offlineMinutes', '20');
    await save();
    expect(open('PUT', PATH)[0].request.body).toMatchObject({ version: 1 });
  });

  it('keeps the entries when someone else saved first, and lets the user choose', async () => {
    const { enter, save, one, values, click, settle, element } = await setup();
    await enter('lowBatteryPercent', '30');
    await save();

    one('PUT', PATH).flush(
      { type: 'urn:pasturetrack:problem:version-conflict' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    one('GET', PATH).flush(settings({ lowBatteryPercent: 45, version: 2 }));
    await settle();

    expect(values()).toEqual(['30', '15']);
    expect(element().textContent).toContain('Someone else changed the thresholds');
    await click('Save my values instead');
    await save();
    expect(one('PUT', PATH).request.body).toEqual({
      lowBatteryPercent: 30,
      offlineMinutes: 15,
      version: 2,
    });
  });

  it('can take the saved values instead', async () => {
    const { enter, save, one, values, click, settle } = await setup();
    await enter('lowBatteryPercent', '30');
    await save();
    one('PUT', PATH).flush(
      { type: 'urn:pasturetrack:problem:version-conflict' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    one('GET', PATH).flush(settings({ lowBatteryPercent: 45, version: 2 }));
    await settle();

    await click('Use the saved values');

    expect(values()).toEqual(['45', '15']);
  });

  it('shows the server’s field messages and keeps the entries', async () => {
    const { enter, save, one, errors, values, settle } = await setup();
    await enter('lowBatteryPercent', '30');
    await save();

    one('PUT', PATH).flush(
      { errors: { lowBatteryPercent: ['Give another number.'] } },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();

    expect(errors()).toEqual(['Give another number.']);
    expect(values()).toEqual(['30', '15']);
  });

  it('says that an unanswered save may have happened', async () => {
    const { enter, save, one, settle, element, values } = await setup();
    await enter('lowBatteryPercent', '30');
    await save();

    one('PUT', PATH).error(new ProgressEvent('error'));
    await settle();

    expect(element().textContent).toContain('may already have been saved');
    expect(values()).toEqual(['30', '15']);
  });

  it('asks before leaving with unsaved changes', async () => {
    const { enter, go, url, settle, values } = await setup();
    await enter('lowBatteryPercent', '30');

    const leaving = go('/elsewhere');
    await settle();
    const dialog = document.querySelector('mat-dialog-container');
    expect(dialog?.textContent).toContain('Leave without saving?');
    [...(dialog?.querySelectorAll('button') ?? [])].find((b) => flat(b) === 'Stay')?.click();
    await vi.advanceTimersByTimeAsync(500);
    await leaving;

    expect([url(), values()]).toEqual(['/settings', ['30', '15']]);
  });

  it('lets a read-only server be looked at but not changed', async () => {
    const { input, element, go, url } = await setup({ writable: false });

    expect(input('lowBatteryPercent').readOnly).toBe(true);
    expect(element().querySelector('button[type="submit"]')).toBeNull();
    await go('/elsewhere');
    expect(url()).toBe('/elsewhere');
  });

  it('can retry when the settings cannot be read', async () => {
    const page = await openForm([{ path: 'settings', component: SettingsPage }], '/settings');
    page.one('GET', '/api/v1/capabilities').flush({ settingsWrites: true });
    page.one('GET', PATH).flush('', { status: 500, statusText: 'Server Error' });
    await page.settle();

    page.find('button').click();
    await page.settle();
    page.one('GET', PATH).flush(settings());
    await page.settle();

    expect((page.find('#lowBatteryPercent') as HTMLInputElement).value).toBe('20');
  });
});
