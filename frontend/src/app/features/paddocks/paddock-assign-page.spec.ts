import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { LivestockDetail, LivestockListItem } from '../../api/livestock-api';
import { openForm } from '../../testing/form-harness';
import { ASSIGN_DEBOUNCE_MS, PaddockAssignPage } from './paddock-assign-page';

const ASSIGN = '/api/v1/paddock-assignments';
const END = '/api/v1/paddock-assignments/end';

const animal = (
  id: number,
  paddockId: number | null = 1,
  changes: Partial<LivestockListItem> = {},
): LivestockListItem => ({
  id,
  identifier: `LV-${id.toString()}`,
  name: null,
  type: 'Cattle',
  paddockId,
  paddockName: paddockId === null ? null : paddockId === 1 ? 'North' : 'South',
  collarIdentifier: null,
  collarStatus: 'Unassigned',
  activeAlertCount: 0,
  paddockAssignmentId: paddockId === null ? null : id * 10 + paddockId,
  ...changes,
});

const detail = (item: LivestockListItem, archivedAt: string | null = null): LivestockDetail => ({
  id: item.id,
  identifier: item.identifier,
  name: item.name,
  type: item.type,
  archivedAt,
  version: 0,
  timeZone: 'Australia/Melbourne',
  paddock:
    item.paddockId === null
      ? null
      : {
          id: item.paddockId,
          name: item.paddockName ?? '',
          assignmentId: item.paddockAssignmentId ?? 0,
        },
  collar: null,
  lastLocation: null,
  activeAlerts: [],
});

const OPTIONS = [
  { id: 1, name: 'North', assignedAnimals: 2 },
  { id: 2, name: 'South', assignedAnimals: 0 },
];

const HERD = [animal(1), animal(2, 2), animal(3, null)];

type Page = Awaited<ReturnType<typeof openForm>>;

async function answerList(page: Page, items = HERD, totalCount = items.length) {
  await page.answer('GET', '/api/v1/livestock', { items, page: 1, pageSize: 25, totalCount });
}

/** The reload after a change: the list and the paddocks are read again. */
async function answerRefresh(page: Page, items = HERD) {
  await answerList(page, items);
  await page.answer('GET', '/api/v1/paddocks', OPTIONS);
}

async function settleDialog(page: Page) {
  await vi.advanceTimersByTimeAsync(500);
  await page.settle();
}

async function inDialog(page: Page, label: string) {
  await settleDialog(page);
  const button = [
    ...document.querySelectorAll<HTMLButtonElement>('mat-dialog-container button'),
  ].find((b) => b.textContent.trim() === label);
  expect(button, label).toBeDefined();
  button?.click();
  await settleDialog(page);
}

const box = (page: Page, identifier: string) => {
  const row = [...page.element().querySelectorAll('.animals label')].find(
    (label) => label.querySelector('.id')?.textContent === identifier,
  );
  expect(row, identifier).toBeDefined();
  return row!.querySelector('input')!; // eslint-disable-line @typescript-eslint/no-non-null-assertion
};

async function tick(page: Page, ...identifiers: string[]) {
  for (const identifier of identifiers) {
    box(page, identifier).click();
    await page.settle();
  }
}

const button = (page: Page, words: RegExp) => {
  const found = [...page.element().querySelectorAll('button')].find((b) =>
    words.test(b.textContent.replace(/\s+/g, ' ').trim()),
  );
  expect(found, words.source).toBeDefined();
  return found!; // eslint-disable-line @typescript-eslint/no-non-null-assertion
};

async function press(page: Page, words: RegExp) {
  button(page, words).click();
  await page.settle();
}

const selected = (page: Page) => page.text('.chosen li > span');

describe('PaddockAssignPage', () => {
  let page: Page;

  async function setup(url = '/paddocks/assign?to=2', writes = true) {
    page = await openForm([{ path: 'paddocks/assign', component: PaddockAssignPage }], url);
    await page.answer('GET', '/api/v1/capabilities', { paddockWrites: writes });
    await page.answer('GET', '/api/v1/paddocks', OPTIONS);
    await answerList(page);
  }

  beforeEach(() => vi.useFakeTimers());
  afterEach(async () => {
    TestBed.inject(MatDialog).closeAll();
    await vi.advanceTimersByTimeAsync(500);
    page.destroy();
    vi.useRealTimers();
  });

  it('asks for a page of animals, never archived ones, and shows where each is', async () => {
    page = await openForm(
      [{ path: 'paddocks/assign', component: PaddockAssignPage }],
      '/paddocks/assign?current=1&find=LV&pg=2',
    );
    const request = page.one('GET', '/api/v1/livestock').request;

    expect(request.params.get('paddockId')).toBe('1');
    expect(request.params.get('search')).toBe('LV');
    expect(request.params.get('page')).toBe('2');
    expect(request.params.get('pageSize')).toBe('25');
  });

  it('says how many would move, and leaves out those already there', async () => {
    await setup();

    await tick(page, 'LV-1', 'LV-2', 'LV-3');

    expect(page.page()).toContain('Selected: 3');
    expect(page.page()).toContain(
      '1 will move from another paddock, 1 will be given one, 1 already there.',
    );
    expect(button(page, /^Assign 2 to South$/).getAttribute('aria-disabled')).toBeNull();
    expect(button(page, /^Remove 2 from paddocks$/)).toBeDefined();
  });

  it('AC-009.2: sends each animal with the assignment shown, once, after confirmation', async () => {
    await setup();
    await tick(page, 'LV-1', 'LV-3');

    await press(page, /^Assign 2 to South$/);
    await inDialog(page, 'Cancel');
    expect(page.open('POST', ASSIGN)).toHaveLength(0);

    await press(page, /^Assign 2 to South$/);
    await inDialog(page, 'Assign');

    expect(box(page, 'LV-1').disabled).toBe(true);
    await press(page, /^Assign 2 to South$/);
    const sent = page.one('POST', ASSIGN);
    expect(sent.request.body).toEqual({
      paddockId: 2,
      animals: [
        { livestockId: 1, expectedAssignmentId: 11 },
        { livestockId: 3, expectedAssignmentId: null },
      ],
    });
    sent.flush({ assigned: [{}, {}], unchanged: [] });
    await page.settle();
    await answerRefresh(page);

    expect(page.page()).toContain('2 animals assigned to South.');
    expect(page.page()).toContain('No animals are selected.');
  });

  it('AC-009.4: takes chosen animals out of their paddocks', async () => {
    await setup();
    await tick(page, 'LV-1', 'LV-2', 'LV-3');

    await press(page, /^Remove 2 from paddocks$/);
    await inDialog(page, 'Remove');

    const sent = page.one('POST', END);
    expect(sent.request.body).toEqual({ assignmentIds: [11, 22] });
    sent.flush({ ended: [{}, {}] });
    await page.settle();
    await answerRefresh(page);
    expect(page.page()).toContain('2 animals removed from their paddocks.');
  });

  it('keeps chosen animals across a search, and lists every one', async () => {
    await setup();
    await tick(page, 'LV-1');

    const search = page.find('input[type="search"]') as HTMLInputElement;
    search.value = 'LV-9';
    search.dispatchEvent(new Event('input'));
    await vi.advanceTimersByTimeAsync(ASSIGN_DEBOUNCE_MS);
    await page.settle();
    await answerList(page, [animal(9)]);

    expect(page.url()).toContain('find=LV-9');
    await tick(page, 'LV-9');
    expect(selected(page)).toEqual(['LV-1 · North', 'LV-9 · North']);
  });

  it('selects only what is on the page', async () => {
    await setup();
    const all = () => page.find('.row.all input') as HTMLInputElement;

    all().click();
    await page.settle();
    expect(selected(page)).toHaveLength(3);
    all().click();
    await page.settle();
    expect(selected(page)).toHaveLength(0);
  });

  it('after a refusal, says who changed, reads them again and sends nothing more', async () => {
    await setup();
    await tick(page, 'LV-1', 'LV-3');
    await press(page, /^Assign 2 to South$/);
    await inDialog(page, 'Assign');

    await page.answer(
      'POST',
      ASSIGN,
      {
        type: 'urn:pasturetrack:problem:paddock-assignments-refused',
        animals: [
          { livestockId: 1, reason: 'Changed' },
          { livestockId: 3, reason: 'Archived' },
        ],
      },
      409,
    );

    expect(page.page()).toContain('Nothing was changed.');
    expect(page.page()).toContain('LV-1 was moved by someone else.');
    expect(page.page()).toContain('LV-3 has been archived.');
    await answerRefresh(page, [animal(1, 2, { paddockAssignmentId: 99 }), animal(2, 2)]);
    await page.answer(
      'GET',
      '/api/v1/livestock/1',
      detail(animal(1, 2, { paddockAssignmentId: 99 })),
    );
    await page.answer(
      'GET',
      '/api/v1/livestock/3',
      detail(animal(3, null), '2027-01-01T00:00:00Z'),
    );
    // The one now there stays chosen, as it is now; the archived one is dropped.
    expect(selected(page)).toEqual(['LV-1 · South']);
    expect(page.open('POST', ASSIGN)).toHaveLength(0);
  });

  it('after a lost answer, reads the selection again and does not resend', async () => {
    await setup();
    await tick(page, 'LV-1');
    await press(page, /^Assign 1 to South$/);
    await inDialog(page, 'Assign');

    await page.lose('POST', ASSIGN);

    expect(page.page()).toContain('may already have been made');
    await answerRefresh(page);
    await page.answer('GET', '/api/v1/livestock/1', detail(animal(1, 2)));
    expect(selected(page)).toEqual(['LV-1 · South']);
    expect(page.open('POST', ASSIGN)).toHaveLength(0);
  });

  it('never lets a list answer replace what was read for a chosen animal', async () => {
    await setup();
    await tick(page, 'LV-1');
    await press(page, /^Assign 1 to South$/);
    await inDialog(page, 'Assign');
    await page.answer(
      'POST',
      ASSIGN,
      {
        type: 'urn:pasturetrack:problem:paddock-assignments-refused',
        animals: [{ livestockId: 1, reason: 'Changed' }],
      },
      409,
    );
    const now = animal(1, null);

    // The animal's own record answers first; the list, read before the last change, comes after.
    await page.answer('GET', '/api/v1/livestock/1', detail(now));
    await answerRefresh(page, [animal(1), animal(2, 2)]);

    expect(selected(page)).toEqual(['LV-1 · No paddock']);
    await press(page, /^Assign 1 to South$/);
    await inDialog(page, 'Assign');
    expect(page.one('POST', ASSIGN).request.body).toEqual({
      paddockId: 2,
      animals: [{ livestockId: 1, expectedAssignmentId: null }],
    });
  });

  it('sends the animals shown as already there too, so that the server checks them', async () => {
    await setup();
    await tick(page, 'LV-1', 'LV-2');

    await press(page, /^Assign 1 to South$/);
    await inDialog(page, 'Assign');

    expect(page.one('POST', ASSIGN).request.body).toEqual({
      paddockId: 2,
      animals: [
        { livestockId: 1, expectedAssignmentId: 11 },
        { livestockId: 2, expectedAssignmentId: 22 },
      ],
    });
  });

  it('offers no row while the list is being read again after a move', async () => {
    await setup();
    await tick(page, 'LV-1');
    await press(page, /^Assign 1 to South$/);
    await inDialog(page, 'Assign');

    await page.answer('POST', ASSIGN, { assigned: [{}], unchanged: [] });

    expect(box(page, 'LV-1').disabled).toBe(true);
    expect((page.find('.row.all input') as HTMLInputElement).disabled).toBe(true);
    await answerRefresh(page);
    expect(box(page, 'LV-1').disabled).toBe(false);
  });

  it('keeps the row the user chose over a slower read of the animal the visit came from', async () => {
    page = await openForm(
      [{ path: 'paddocks/assign', component: PaddockAssignPage }],
      '/paddocks/assign?animal=1',
    );
    await page.answer('GET', '/api/v1/capabilities', { paddockWrites: true });
    await page.answer('GET', '/api/v1/paddocks', OPTIONS);
    await answerList(page, [animal(1, 2)]);

    await tick(page, 'LV-1');

    // The read is cancelled, so its older answer can no longer arrive.
    expect(page.open('GET', '/api/v1/livestock/1')).toHaveLength(0);
    expect(selected(page)).toEqual(['LV-1 · South']);
  });

  it.each([
    ['unticked again', (p: Page) => tick(p, 'LV-1', 'LV-1')],
    [
      'removed from the list of chosen',
      async (p: Page) => {
        await tick(p, 'LV-1');
        await press(p, /^Deselect$/);
      },
    ],
    [
      'cleared with the rest',
      async (p: Page) => {
        await tick(p, 'LV-1');
        await press(p, /^Clear selection$/);
      },
    ],
    [
      'unticked with the page',
      async (p: Page) => {
        for (let i = 0; i < 2; i++) {
          (p.find('.row.all input') as HTMLInputElement).click();
          await p.settle();
        }
      },
    ],
  ])(
    'does not choose the animal again when its late read arrives after it was %s',
    async (_, undo) => {
      page = await openForm(
        [{ path: 'paddocks/assign', component: PaddockAssignPage }],
        '/paddocks/assign?animal=1',
      );
      await page.answer('GET', '/api/v1/capabilities', { paddockWrites: true });
      await page.answer('GET', '/api/v1/paddocks', OPTIONS);
      await answerList(page);
      await undo(page);

      // Cancelled, so there is nothing left to answer.
      expect(page.open('GET', '/api/v1/livestock/1')).toHaveLength(0);
      expect(selected(page)).toEqual([]);
    },
  );

  it('still chooses the animal the visit came from after another one is chosen', async () => {
    page = await openForm(
      [{ path: 'paddocks/assign', component: PaddockAssignPage }],
      '/paddocks/assign?animal=1',
    );
    await page.answer('GET', '/api/v1/capabilities', { paddockWrites: true });
    await page.answer('GET', '/api/v1/paddocks', OPTIONS);
    await answerList(page);

    await tick(page, 'LV-2');
    await page.answer('GET', '/api/v1/livestock/1', detail(animal(1)));

    expect(selected(page)).toEqual(['LV-1 · North', 'LV-2 · South']);
  });

  it('drops a search not yet applied when the address moves on, as with Back', async () => {
    await setup('/paddocks/assign');
    const search = page.find('input[type="search"]') as HTMLInputElement;
    search.value = 'LV-1';
    search.dispatchEvent(new Event('input'));

    await page.go('/paddocks/assign?find=LV-2');
    await vi.advanceTimersByTimeAsync(ASSIGN_DEBOUNCE_MS);
    await page.settle();

    expect(page.url()).toBe('/paddocks/assign?find=LV-2');
    expect(search.value).toBe('LV-2');
  });

  it('asks for another paddock when the chosen one has been retired', async () => {
    await setup();
    await tick(page, 'LV-1');
    await press(page, /^Assign 1 to South$/);
    await inDialog(page, 'Assign');

    await page.answer('POST', ASSIGN, { type: 'urn:pasturetrack:problem:paddock-retired' }, 409);

    expect(page.page()).toContain('no longer in use');
    await answerList(page);
    await page.answer('GET', '/api/v1/paddocks', [OPTIONS[0]]);
    expect(page.page()).toContain('Choose a paddock to assign');
    expect(selected(page)).toEqual(['LV-1 · North']);
  });

  it('starts with the animal the visit came from, and goes back to it', async () => {
    page = await openForm(
      [{ path: 'paddocks/assign', component: PaddockAssignPage }],
      '/paddocks/assign?animal=7&type=Sheep&page=3',
    );
    await page.answer('GET', '/api/v1/capabilities', { paddockWrites: true });
    await page.answer('GET', '/api/v1/paddocks', OPTIONS);
    await answerList(page);
    await page.answer('GET', '/api/v1/livestock/7', detail(animal(7)));

    expect(selected(page)).toEqual(['LV-7 · North']);
    expect(page.find('a.back').getAttribute('href')).toBe('/livestock/7?type=Sheep&page=3');
  });

  it('offers nothing on a read-only server', async () => {
    page = await openForm(
      [{ path: 'paddocks/assign', component: PaddockAssignPage }],
      '/paddocks/assign',
    );
    await page.answer('GET', '/api/v1/capabilities', { paddockWrites: false });

    expect(page.page()).toContain('not available on this server');
    expect(page.element().querySelector('input[type="checkbox"]')).toBeNull();
  });
});
