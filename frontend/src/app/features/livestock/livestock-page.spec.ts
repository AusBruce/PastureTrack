import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting,
  TestRequest,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { LivestockList, LivestockListItem } from '../../api/livestock-api';
import { appConfig } from '../../app.config';
import { provideFakeBreakpoints } from '../../testing/fake-breakpoints';
import { LivestockPage, SEARCH_DEBOUNCE_MS } from './livestock-page';

const animal = (changes: Partial<LivestockListItem> = {}): LivestockListItem => ({
  id: 1,
  identifier: 'LV-0001',
  name: 'Willow 1',
  type: 'Cattle',
  paddockId: 3,
  paddockName: 'North Ridge',
  collarIdentifier: 'COL-1001',
  collarStatus: 'Online',
  activeAlertCount: 1,
  paddockAssignmentId: null,
  ...changes,
});

const BARE = animal({
  id: 2,
  identifier: 'LV-0002',
  name: null,
  type: 'Sheep',
  paddockId: null,
  paddockName: null,
  collarIdentifier: null,
  collarStatus: 'Unassigned',
  activeAlertCount: 0,
  paddockAssignmentId: null,
});

const answer = (items = [animal(), BARE], totalCount = 520, page = 1): LivestockList => ({
  items,
  page,
  pageSize: 25,
  totalCount,
});

async function setup(url = '/livestock', { mobile = false, paddocksFail = false } = {}) {
  const breakpoints = provideFakeBreakpoints(mobile);
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      provideRouter([{ path: 'livestock', component: LivestockPage }]),
      breakpoints.provider,
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  const harness = await RouterTestingHarness.create();
  const router = TestBed.inject(Router);
  const http = TestBed.inject(HttpTestingController);
  router.setUpLocationChangeListener(); // so that Back and Forward reach the router
  await router.navigateByUrl(url);
  TestBed.tick();

  const element = (): HTMLElement => {
    const rendered = harness.routeNativeElement;
    if (!rendered) {
      throw new Error('Nothing is rendered');
    }
    return rendered;
  };
  // Lets promises and due timers run; a pending request keeps the application unstable.
  const settle = async (ms = 0) => {
    await vi.advanceTimersByTimeAsync(ms);
    TestBed.tick();
  };
  const listRequests = () => http.match((r) => r.url === '/api/v1/livestock');
  const request = (): TestRequest => {
    const open = listRequests().filter((r) => !r.cancelled);
    expect(open).toHaveLength(1);
    return open[0];
  };
  const respond = async (body = answer()) => {
    request().flush(body);
    await settle();
  };
  const text = (selector: string) =>
    [...element().querySelectorAll(selector)].map((node) =>
      node.textContent.replace(/\s+/g, ' ').trim(),
    );
  const search = (): HTMLInputElement => {
    const input = element().querySelector('input');
    if (!input) {
      throw new Error('There is no search box');
    }
    return input;
  };
  const type = async (value: string, wait = SEARCH_DEBOUNCE_MS) => {
    search().value = value;
    search().dispatchEvent(new Event('input'));
    await settle(wait);
  };
  const go = async (to: string) => {
    await router.navigateByUrl(to);
    await settle();
  };
  const button = (label: string) =>
    [...element().querySelectorAll('button')].find((b) => b.textContent.trim().startsWith(label));
  const click = async (label: string) => {
    button(label)?.click();
    await settle();
  };
  const status = () => text('[role="status"]')[0];

  const paddocks = http.expectOne('/api/v1/paddocks');
  if (paddocksFail) {
    paddocks.flush('boom', { status: 500, statusText: 'Server Error' });
  } else {
    paddocks.flush([{ id: 3, name: 'North Ridge' }]);
  }
  return {
    harness,
    router,
    http,
    element,
    settle,
    listRequests,
    request,
    respond,
    text,
    search,
    type,
    go,
    button,
    click,
    status,
    breakpoints,
  };
}

describe('LivestockPage', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('asks once for the first page and announces that it is loading', async () => {
    const { request, status, element } = await setup();

    const { params } = request().request;

    expect(params.toString()).toBe('sort=identifier&page=1&pageSize=25');
    expect(status()).toBe('Loading livestock…');
    expect(element().querySelector('table')).toBeNull();
  });

  it('shows the animals, saying what is missing', async () => {
    const { respond, element, status, text } = await setup();

    await respond();

    expect(status()).toBe('520 animals');
    expect(text('app-livestock-filters mat-select')).toEqual([
      'All paddocks',
      'All types',
      'Any collar status',
      'Any alert state',
    ]);
    const rows = [...element().querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('th, td')].map((cell) => cell.textContent.trim()),
    );
    expect(rows).toEqual([
      ['LV-0001', 'Willow 1', 'Cattle', 'North Ridge', 'Online', '1 active'],
      ['LV-0002', 'Name unavailable', 'Sheep', 'Unassigned paddock', 'No collar assigned', 'None'],
    ]);
  });

  it('shows cards in place of the table on a narrow screen', async () => {
    const { respond, element, text, button } = await setup('/livestock', { mobile: true });

    await respond();

    expect(element().querySelector('table')).toBeNull();
    expect(text('li h2')).toEqual(['LV-0001', 'LV-0002']);
    expect(text('li')[1]).toContain('No collar assigned');
    expect(button('Filters and sorting')?.getAttribute('aria-expanded')).toBe('false');
  });

  it('waits for typing to stop before searching, and returns to page 1', async () => {
    const { respond, type, listRequests, request, router } = await setup('/livestock?page=3');
    await respond(answer([animal()], 520, 3));

    await type('L', 100);
    await type('LV', 100);
    await type('LV-0', SEARCH_DEBOUNCE_MS - 1);
    expect(listRequests()).toHaveLength(0);
    await type('LV-0', 1 + SEARCH_DEBOUNCE_MS);

    expect(request().request.params.get('search')).toBe('LV-0');
    expect(router.url).toBe('/livestock?search=LV-0');
  });

  it('does not repeat a search that is already shown', async () => {
    const { respond, type, listRequests, search } = await setup('/livestock?search=bella');
    await respond();

    await type('bella ');
    await type('bell', 100);
    await type('bella');

    expect(listRequests()).toHaveLength(0);
    expect(search().value).toBe('bella');
  });

  it('cancels a request that a newer query has replaced', async () => {
    const { listRequests, type, request, text } = await setup();
    const first = listRequests()[0];

    await type('zed');

    expect(first.cancelled).toBe(true);
    request().flush(answer([animal({ identifier: 'NEWEST' })], 1));
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
    expect(text('tbody th')).toEqual(['NEWEST']);
  });

  it('restores the controls from the address', async () => {
    const { search, respond, text } = await setup(
      '/livestock?search=CT&type=Cattle&collarStatus=Offline&alertState=None&paddockId=3&sort=-name&page=2&pageSize=10',
    );

    await respond(answer([animal()], 30, 2));

    expect(search().value).toBe('CT');
    expect(text('app-livestock-filters mat-select')).toEqual([
      'North Ridge',
      'Cattle',
      'Offline',
      'No active alert',
    ]);
  });

  it('sends every filter in one request', async () => {
    const { request } = await setup(
      '/livestock?search=CT&type=Cattle&collarStatus=Offline&alertState=None&paddockId=3&sort=-name&page=2&pageSize=10',
    );

    expect(Object.fromEntries(new URLSearchParams(request().request.params.toString()))).toEqual({
      search: 'CT',
      paddockId: '3',
      type: 'Cattle',
      collarStatus: 'Offline',
      alertState: 'None',
      sort: '-name',
      page: '2',
      pageSize: '10',
    });
  });

  it('corrects an address it cannot understand, without asking twice', async () => {
    const { request, router, settle, listRequests } = await setup('/livestock?type=Goat&page=-4');

    expect(request().request.params.toString()).toBe('sort=identifier&page=1&pageSize=25');
    await settle();
    expect(router.url).toBe('/livestock');
    expect(listRequests()).toHaveLength(0);
  });

  it('sorts from the column headers, keeping filters and returning to page 1', async () => {
    const { respond, click, request, router, element } = await setup(
      '/livestock?type=Sheep&page=2',
    );
    await respond(answer([BARE], 208, 2));

    await click('Name');
    expect(router.url).toBe('/livestock?type=Sheep&sort=name');
    await respond();
    await click('Name');

    expect(request().request.params.get('sort')).toBe('-name');
    await vi.advanceTimersByTimeAsync(0);
    expect(element().querySelector('[aria-sort]')?.textContent).toContain('Name');
  });

  it('turns pages through the address', async () => {
    const { respond, element, settle, router, request } = await setup();
    await respond();
    const paginator = (label: string) =>
      element().querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`);

    paginator('Next page')?.click();
    await settle();

    expect(router.url).toBe('/livestock?page=2');
    expect(request().request.params.get('page')).toBe('2');
  });

  it('keeps the last answer on screen while the next one loads', async () => {
    const { respond, go, text, status } = await setup();
    await respond();

    await go('/livestock?type=Sheep');

    expect(status()).toBe('Updating…');
    expect(text('tbody th')).toEqual(['LV-0001', 'LV-0002']);
  });

  it('follows Back and Forward, abandoning a search not yet applied', async () => {
    const { respond, go, type, search, settle, listRequests, router } = await setup();
    await respond();
    await go('/livestock?type=Sheep');
    await respond();
    await type('half typed', 100);

    TestBed.inject(Location).back();
    await settle(SEARCH_DEBOUNCE_MS * 2);

    expect(router.url).toBe('/livestock');
    expect(search().value).toBe('');
    expect(listRequests().filter((r) => !r.cancelled)).toHaveLength(1);

    TestBed.inject(Location).forward();
    await settle(1);

    expect(router.url).toBe('/livestock?type=Sheep');
  });

  it('applies a chosen filter at once, with any typed text, and returns to page 1', async () => {
    const { respond, element, settle, router, type, request } = await setup('/livestock?page=4');
    await respond(answer([animal()], 520, 4));
    await type('will', 100);

    // An arrow key on a closed select chooses the next option: the first type is Cattle.
    element()
      .querySelector('mat-select[formcontrolname="type"]')
      // MatSelect reads `keyCode`.
      // eslint-disable-next-line @typescript-eslint/no-deprecated
      ?.dispatchEvent(new KeyboardEvent('keydown', { keyCode: 40 }));
    await settle();

    expect(router.url).toBe('/livestock?search=will&type=Cattle');
    expect(request().request.params.get('page')).toBe('1');
    await settle(SEARCH_DEBOUNCE_MS * 2);
    expect(router.url).toBe('/livestock?search=will&type=Cattle');
  });

  it('clears the search and filters but keeps the sort, even mid-typing', async () => {
    const { respond, type, click, router, search, settle } = await setup(
      '/livestock?search=zz&type=Sheep&sort=-name',
    );
    await respond(answer([], 0));

    await type('zzz', 100);
    await click('Show all livestock');
    await settle(SEARCH_DEBOUNCE_MS * 2);

    expect(router.url).toBe('/livestock?sort=-name');
    expect(search().value).toBe('');
  });

  it('tells no match apart from no records', async () => {
    const { respond, element, go, button } = await setup('/livestock?search=nobody');

    await respond(answer([], 0));
    expect(element().textContent).toContain('No animals match');
    expect(button('Show all livestock')).toBeDefined();

    await go('/livestock');
    await respond(answer([], 0));
    expect(element().textContent).toContain('There are no livestock records yet.');
    expect(button('Show all livestock')).toBeUndefined();
  });

  it('moves a page past the end to the last page', async () => {
    const { respond, router, request } = await setup('/livestock?page=99');

    await respond(answer([], 520, 99));

    expect(router.url).toBe('/livestock?page=21');
    expect(request().request.params.get('page')).toBe('21');
  });

  it('offers a retry when only the paddock list fails, then restores the filter', async () => {
    const { respond, settle, button, element, http, text, harness, listRequests } = await setup(
      '/livestock?paddockId=3',
      { paddocksFail: true },
    );
    const root = harness.fixture.nativeElement as HTMLElement;
    document.body.append(root);
    await respond();
    expect(element().textContent).toContain('The paddock filter could not be loaded.');

    const retry = button('Retry paddocks');
    retry?.focus();
    retry?.click();
    await settle();
    expect(button('Retrying paddocks…')).toBe(retry);
    http.expectOne('/api/v1/paddocks').flush([{ id: 3, name: 'North Ridge' }]);
    await settle();

    expect(listRequests()).toHaveLength(0);
    expect(element().textContent).not.toContain('could not be loaded');
    expect(text('app-livestock-filters mat-select')[0]).toBe('North Ridge');
    expect(document.activeElement?.getAttribute('formcontrolname')).toBe('paddockId');
    root.remove();
  });

  it('reports a failure as a failure, then recovers on retry and takes focus', async () => {
    const { request, settle, element, button, respond, status, text, harness } = await setup();
    document.body.append(harness.fixture.nativeElement as HTMLElement);
    request().flush('boom', { status: 500, statusText: 'Server Error' });
    await settle();

    expect(element().querySelector('[role="alert"]')?.textContent).toContain('could not be loaded');
    expect(status()).toBe('Livestock could not be loaded.');
    expect(element().textContent).not.toMatch(/0 animals|No animals match|boom/);
    const retry = button('Retry');
    retry?.focus();
    retry?.click();
    await settle();
    expect(button('Retrying…')).toBe(retry);
    expect(document.activeElement).toBe(retry);

    await respond();

    expect(text('tbody th')).toEqual(['LV-0001', 'LV-0002']);
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Results');
    (harness.fixture.nativeElement as HTMLElement).remove();
  });

  describe('registering', () => {
    const link = (element: HTMLElement) =>
      [...element.querySelectorAll('a')].find((a) => a.textContent.includes('Register animal'));

    it('is offered, keeping the list query, once the server says it accepts changes', async () => {
      const { http, element, settle } = await setup('/livestock?type=Sheep&sort=-name&page=2');
      expect(link(element())).toBeUndefined();

      http.expectOne('/api/v1/capabilities').flush({ livestockWrites: true });
      await settle();

      expect(link(element())?.getAttribute('href')).toBe(
        '/livestock/new?type=Sheep&sort=-name&page=2',
      );
    });

    it('is not offered where the server refuses changes', async () => {
      const { http, element, settle } = await setup();

      http.expectOne('/api/v1/capabilities').flush({ livestockWrites: false });
      await settle();

      expect(link(element())).toBeUndefined();
    });
  });
});
