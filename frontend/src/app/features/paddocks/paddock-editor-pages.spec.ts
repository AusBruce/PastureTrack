import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { By } from '@angular/platform-browser';
import { Paddock } from '../../api/paddocks-api';
import { MapCanvas } from '../../shared/map/map-canvas';
import { unsavedChangesGuard } from '../../shared/unsaved-changes';
import { openForm } from '../../testing/form-harness';
import { PaddockDetailPage } from './paddock-detail-page';
import { PaddockEditPage } from './paddock-edit-page';
import { PaddockNewPage } from './paddock-new-page';
import { PaddocksPage } from './paddocks-page';

const ROUTES = [
  { path: 'paddocks', component: PaddocksPage },
  { path: 'paddocks/new', component: PaddockNewPage, canDeactivate: [unsavedChangesGuard] },
  { path: 'paddocks/:id/edit', component: PaddockEditPage, canDeactivate: [unsavedChangesGuard] },
  { path: 'paddocks/:id', component: PaddockDetailPage },
];

const CORNERS = [
  { latitude: -36.7, longitude: 144.2 },
  { latitude: -36.7, longitude: 144.21 },
  { latitude: -36.71, longitude: 144.21 },
];

const paddock = (changes: Partial<Paddock> = {}): Paddock => ({
  id: 1,
  name: 'North',
  boundary: CORNERS,
  version: 2,
  assignedAnimals: 0,
  retiredAt: null,
  ...changes,
});

const conflict = (type: string, extra: object = {}) => ({
  type: `urn:pasturetrack:problem:${type}`,
  ...extra,
});

type Page = Awaited<ReturnType<typeof openForm>>;

const answerShared = async (page: Page, writes = true) => {
  await page.answer('GET', '/api/v1/capabilities', { paddockWrites: writes });
  await page.answer('GET', '/api/v1/config', { tiles: null, refreshSeconds: 10 });
};

const fields = (page: Page, row: number) =>
  ['latitude', 'longitude'].map(
    (axis) =>
      page.find(
        `[data-point="${row.toString()}"] input[formcontrolname="${axis}"]`,
      ) as HTMLInputElement,
  );

const values = (page: Page) =>
  [...page.element().querySelectorAll('[data-point]')].map((_, row) =>
    fields(page, row).map((input) => input.value),
  );

async function give(
  page: Page,
  row: number,
  latitude: number | string,
  longitude: number | string,
) {
  for (const [input, value] of [
    [fields(page, row)[0], latitude],
    [fields(page, row)[1], longitude],
  ] as const) {
    input.value = String(value);
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('blur'));
  }
  await page.settle();
}

/** A dialog takes a moment to open and to close. */
async function settleDialog(page: Page) {
  await vi.advanceTimersByTimeAsync(500);
  await page.settle();
}

/** Presses a button of the open dialog, found by its words. */
async function inDialog(page: Page, label: string) {
  await settleDialog(page);
  const button = [
    ...document.querySelectorAll<HTMLButtonElement>('mat-dialog-container button'),
  ].find((b) => b.textContent.trim() === label);
  expect(button, label).toBeDefined();
  button?.click();
  await settleDialog(page);
}

describe('paddock pages', () => {
  let page: Page;

  beforeEach(() => vi.useFakeTimers());
  afterEach(async () => {
    TestBed.inject(MatDialog).closeAll();
    await vi.advanceTimersByTimeAsync(500);
    page.destroy();
    vi.useRealTimers();
  });

  /** The map component, to raise what a click or a drag on it would. */
  const canvas = (harness: Page): MapCanvas => {
    return harness.debug().query(By.directive(MapCanvas)).componentInstance as MapCanvas;
  };

  describe('new paddock', () => {
    async function setup(writes = true) {
      page = await openForm(ROUTES, '/paddocks/new');
      await answerShared(page, writes);
      await page.answer('GET', '/api/v1/map/paddocks', []);
    }

    it('sends the name and the corners typed, then shows the paddock', async () => {
      await setup();
      await page.type('name', '  East  ');
      await give(page, 0, -36.7, 144.2);
      await give(page, 1, -36.7, 144.21);
      await give(page, 2, -36.71, 144.21);

      await page.submit();
      await page.submit();

      const sent = page.one('POST', '/api/v1/paddocks');
      expect(sent.request.body).toEqual({ name: 'East', boundary: CORNERS });
      sent.flush(paddock({ id: 9, name: 'East' }), { status: 201, statusText: 'Created' });
      await page.arrive('/paddocks/9');
      await answerShared(page);
      await page.answer('GET', '/api/v1/paddocks/9', paddock({ id: 9, name: 'East' }));
      expect(page.page()).toContain('Paddock created.');
    });

    it('AC-008.3: sends nothing invalid, and moves to the first thing wrong', async () => {
      await setup();

      await page.submit();

      expect(page.open('POST', '/api/v1/paddocks')).toHaveLength(0);
      expect(page.page()).toContain('Enter a paddock name.');
      expect(page.focused()).toBe(page.find('input[formcontrolname="name"]'));
    });

    it('AC-008.2: says why a crossing boundary is refused, as soon as it is complete', async () => {
      await setup();
      await page.type('name', 'Bow');
      await give(page, 0, 0, 0);
      await give(page, 1, 1, 1);
      await give(page, 2, 1, 0);
      await page.click('Add point');
      await give(page, 3, 0, 1);

      expect(page.text('.shape-problem')).toEqual([
        'The boundary crosses or touches itself near latitude 0.500000, longitude 0.500000.',
      ]);
      await page.submit();
      expect(page.open('POST', '/api/v1/paddocks')).toHaveLength(0);
      expect(page.focused()).toBe(page.find('.shape-problem'));
    });

    it('adds, inserts and removes points from the keyboard, keeping focus on the fields', async () => {
      await setup();
      await give(page, 0, 0, 0);
      await give(page, 1, 0, 2);

      const button = (label: string) => page.find(`button[aria-label="${label}"]`);
      button('Insert a point after point 1').click();
      await page.settle();

      expect(values(page)).toEqual([
        ['0', '0'],
        ['0', '1'],
        ['0', '2'],
        ['', ''],
      ]);
      expect(page.focused()).toBe(fields(page, 1)[0]);

      button('Remove point 2').click();
      await page.settle();
      expect(values(page)).toEqual([
        ['0', '0'],
        ['0', '2'],
        ['', ''],
      ]);
      expect(page.focused()).toBe(fields(page, 1)[0]);

      await page.click('Add point');
      expect(values(page)).toHaveLength(4);
      expect(page.focused()).toBe(fields(page, 3)[0]);
    });

    it('fills the first empty point from a click on the map, then adds more', async () => {
      await setup();
      const clicked = canvas(page);
      await give(page, 0, 1, 1);

      for (const latitude of [2, 3, 4]) {
        clicked.mapClicked.emit({ latitude, longitude: latitude });
        await page.settle();
      }

      expect(values(page)).toEqual([
        ['1', '1'],
        ['2', '2'],
        ['3', '3'],
        ['4', '4'],
      ]);
      expect(clicked.draft()).toHaveLength(4);
    });

    it('draws what the fields say and writes back what is dragged', async () => {
      await setup();
      const drawn = canvas(page);
      await give(page, 0, -36.7, 144.2);

      expect(drawn.draft()).toEqual([CORNERS[0], null, null]);
      drawn.cornerMoved.emit({ index: 0, point: { latitude: -36.8, longitude: 144.3 } });
      await page.settle();

      expect(values(page)[0]).toEqual(['-36.8', '144.3']);
      expect(drawn.draft()?.[0]).toEqual({ latitude: -36.8, longitude: 144.3 });
    });

    it('clears the points only once that is confirmed', async () => {
      await setup();
      await give(page, 0, 1, 1);

      await page.click('Clear points');
      await inDialog(page, 'Cancel');
      expect(values(page)[0]).toEqual(['1', '1']);

      await page.click('Clear points');
      await inDialog(page, 'Clear points');
      expect(values(page)).toEqual([
        ['', ''],
        ['', ''],
        ['', ''],
      ]);
    });

    it('keeps the entries and marks the name when the server says it is taken', async () => {
      await setup();
      await page.type('name', 'North');
      await give(page, 0, 0, 0);
      await give(page, 1, 0, 1);
      await give(page, 2, 1, 0);
      await page.submit();

      await page.answer(
        'POST',
        '/api/v1/paddocks',
        conflict('duplicate-name', { errors: { name: ['Another paddock has this name.'] } }),
        409,
      );

      expect(page.text('mat-error')).toContain('Another paddock has this name.');
      expect(values(page)[1]).toEqual(['0', '1']);
      expect(page.focused()).toBe(page.find('input[formcontrolname="name"]'));
    });

    it('says that a lost answer may mean the paddock exists, and does not send again', async () => {
      await setup();
      await page.type('name', 'East');
      await give(page, 0, 0, 0);
      await give(page, 1, 0, 1);
      await give(page, 2, 1, 0);
      await page.submit();

      await page.lose('POST', '/api/v1/paddocks');

      expect(page.page()).toContain('may already have been created');
      expect(page.open('POST', '/api/v1/paddocks')).toHaveLength(0);
    });

    it('asks before leaving with unsaved changes', async () => {
      await setup();
      await page.type('name', 'East');

      const leaving = page.go('/paddocks/1');
      await page.settle();
      await inDialog(page, 'Keep editing');
      await leaving;

      expect(page.url()).toBe('/paddocks/new');
    });

    it('shows the editing buttons as unavailable while a save is out', async () => {
      await setup();
      await page.type('name', 'East');
      await give(page, 0, 0, 0);
      await give(page, 1, 0, 1);
      await give(page, 2, 1, 0);

      await page.submit();

      for (const label of ['Remove point 1', 'Insert a point after point 1']) {
        const button = page.find(`button[aria-label="${label}"]`);
        expect(button.getAttribute('aria-disabled'), label).toBe('true');
        button.click();
      }
      await page.settle();
      expect(values(page)).toHaveLength(3);
      await page.lose('POST', '/api/v1/paddocks');
    });

    it('offers no form on a read-only server', async () => {
      await setup(false);

      expect(page.page()).toContain('not available on this server');
      expect(page.element().querySelector('form')).toBeNull();
    });
  });

  describe('edit paddock', () => {
    async function setup(saved = paddock()) {
      page = await openForm(ROUTES, '/paddocks/1/edit');
      await answerShared(page);
      await page.answer('GET', '/api/v1/map/paddocks', []);
      await page.answer('GET', '/api/v1/paddocks/1', saved);
    }

    it('loads the stored boundary and saves with the version that was shown', async () => {
      await setup();
      expect(values(page)).toEqual(CORNERS.map((c) => [String(c.latitude), String(c.longitude)]));

      await page.type('name', 'Northern');
      await page.submit();

      expect(page.one('PUT', '/api/v1/paddocks/1').request.body).toEqual({
        name: 'Northern',
        boundary: CORNERS,
        version: 2,
      });
    });

    it('shows what someone else saved and keeps the entries until the user chooses', async () => {
      await setup();
      await page.type('name', 'Mine');
      await page.submit();

      await page.answer('PUT', '/api/v1/paddocks/1', conflict('version-conflict'), 409);
      await page.answer('GET', '/api/v1/paddocks/1', paddock({ name: 'Theirs', version: 3 }));

      expect(page.page()).toContain('Saved now: Theirs');
      expect((page.find('input[formcontrolname="name"]') as HTMLInputElement).value).toBe('Mine');
      await page.submit();
      expect(page.one('PUT', '/api/v1/paddocks/1').request.body).toMatchObject({
        name: 'Mine',
        version: 3,
      });
    });

    it('takes the saved values when asked to', async () => {
      await setup();
      await page.type('name', 'Mine');
      await page.submit();
      await page.answer('PUT', '/api/v1/paddocks/1', conflict('version-conflict'), 409);
      await page.answer('GET', '/api/v1/paddocks/1', paddock({ name: 'Theirs', version: 3 }));

      await page.click('Use the saved values');

      expect((page.find('input[formcontrolname="name"]') as HTMLInputElement).value).toBe('Theirs');
      expect(page.page()).not.toContain('Someone else changed');
    });

    it('ends when the paddock has been retired meanwhile', async () => {
      await setup();
      await page.type('name', 'Mine');
      await page.submit();

      await page.answer('PUT', '/api/v1/paddocks/1', conflict('paddock-retired'), 409);

      expect(page.page()).toContain('has been retired');
      expect(page.element().querySelector('form')).toBeNull();
    });
  });

  describe('paddock detail and list', () => {
    async function setup(saved = paddock(), writes = true) {
      page = await openForm(ROUTES, '/paddocks/1');
      await answerShared(page, writes);
      await page.answer('GET', '/api/v1/paddocks/1', saved);
    }

    it('AC-008.4: says how many animals must be moved, without sending anything', async () => {
      await setup(paddock({ assignedAnimals: 3 }));

      await page.click('Retire paddock');

      expect(page.page()).toContain('3 animals are assigned to this paddock.');
      expect(page.open('DELETE', '/api/v1/paddocks/1')).toHaveLength(0);
    });

    it('AC-008.4: shows the server’s count when animals arrived meanwhile', async () => {
      await setup();
      await page.click('Retire paddock');
      await inDialog(page, 'Retire paddock');

      await page.answer(
        'DELETE',
        '/api/v1/paddocks/1',
        conflict('paddock-occupied', { assignedAnimals: 1 }),
        409,
      );

      expect(page.page()).toContain('1 animal is assigned to this paddock.');
      await page.answer('GET', '/api/v1/paddocks/1', paddock({ assignedAnimals: 1 }));
    });

    it('AC-008.5: asks first, then retires the version shown and returns to the list', async () => {
      await setup();
      await page.click('Retire paddock');
      await inDialog(page, 'Cancel');
      expect(page.open('DELETE', '/api/v1/paddocks/1')).toHaveLength(0);

      await page.click('Retire paddock');
      await inDialog(page, 'Retire paddock');

      const sent = page.one('DELETE', '/api/v1/paddocks/1');
      expect(sent.request.params.get('version')).toBe('2');
      sent.flush(null, { status: 204, statusText: 'No Content' });
      await page.arrive('/paddocks');
      await answerShared(page);
      await page.answer('GET', '/api/v1/map/paddocks', []);
      expect(page.page()).toContain('North was retired.');
      expect(page.page()).toContain('No paddocks');
    });

    it('reads the paddock again after an unconfirmed retirement', async () => {
      await setup();
      await page.click('Retire paddock');
      await inDialog(page, 'Retire paddock');

      await page.lose('DELETE', '/api/v1/paddocks/1');
      await page.answer(
        'GET',
        '/api/v1/paddocks/1',
        paddock({ retiredAt: '2027-01-01T00:00:00Z' }),
      );

      expect(page.page()).toContain('may already have been retired');
      expect(page.page()).toContain('This paddock has been retired.');
      expect(page.page()).not.toContain('Edit paddock');
    });

    it('still says it may be retired when the paddock cannot be read again', async () => {
      await setup();
      await page.click('Retire paddock');
      await inDialog(page, 'Retire paddock');

      await page.lose('DELETE', '/api/v1/paddocks/1');
      await page.lose('GET', '/api/v1/paddocks/1');

      expect(page.page()).toContain('may already have been retired');
      expect(page.page()).toContain('Retry');
    });

    it('offers no changes on a read-only server', async () => {
      await setup(paddock(), false);

      expect(page.page()).toContain('Boundary points');
      expect(page.page()).not.toContain('Edit paddock');
      expect(page.page()).not.toContain('Retire paddock');
    });

    it('lists the paddocks with their counts', async () => {
      page = await openForm(ROUTES, '/paddocks');
      await answerShared(page);
      await page.answer('GET', '/api/v1/map/paddocks', [
        { id: 1, name: 'North', boundary: CORNERS, assignedAnimals: 1 },
        { id: 2, name: 'South', boundary: null, assignedAnimals: 0 },
      ]);

      expect(page.text('li')).toEqual([
        'North 1 animal assigned',
        'South 0 animals assigned · boundary unavailable',
      ]);
    });
  });
});
