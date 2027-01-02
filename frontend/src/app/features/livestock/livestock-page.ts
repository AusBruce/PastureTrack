import { BreakpointObserver } from '@angular/cdk/layout';
import { DOCUMENT } from '@angular/common';
import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  linkedSignal,
  ResourceStatus,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map, merge, skip, switchMap, takeUntil, timer } from 'rxjs';
import { canWriteLivestock, CapabilitiesApi } from '../../api/capabilities-api';
import {
  LivestockApi,
  LivestockList,
  LivestockQuery,
  LivestockSort,
  PAGE_SIZES,
} from '../../api/livestock-api';
import { PaddocksApi } from '../../api/paddocks-api';
import { liveRefresh } from '../../core/live-refresh';
import { PageHeader } from '../../shared/page-header';
import { LivestockCards } from './livestock-cards';
import { ALL_PADDOCKS, LivestockFilters, LivestockForm } from './livestock-filters';
import {
  activeFilterCount,
  DEFAULT_QUERY,
  needsCorrection,
  parseQuery,
  sameQuery,
  toParams,
} from './livestock-query';
import { LivestockTable } from './livestock-table';

export const SEARCH_DEBOUNCE_MS = 300;
const COMPACT_QUERY = '(max-width: 767.98px)';

/**
 * The address holds the query. Controls change the address, and the address drives the request and
 * the controls, so refresh, Back, Forward and shared links all behave alike.
 */
@Component({
  selector: 'app-livestock-page',
  imports: [
    LivestockCards,
    LivestockFilters,
    LivestockTable,
    MatButtonModule,
    MatPaginatorModule,
    PageHeader,
    RouterLink,
  ],
  templateUrl: './livestock-page.html',
  styleUrl: './livestock-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(LivestockApi);
  private readonly document = inject(DOCUMENT);
  private readonly region = viewChild.required<ElementRef<HTMLElement>>('region');
  private readonly filters = viewChild.required(LivestockFilters);
  private retryRequested = false;
  private paddockRetryRequested = false;

  protected readonly pageSizes = [...PAGE_SIZES];

  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly query = computed(() => parseQuery(this.params()), { equal: sameQuery });
  protected readonly filterCount = computed(() => activeFilterCount(this.query()));
  /** The query to carry to the registration page and back. */
  protected readonly listParams = computed(() => toParams(this.query()));

  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly canRegister = computed(() => canWriteLivestock(this.capabilities));

  /** A new query cancels the request for the old one, so a late answer cannot replace a newer one. */
  private readonly results = rxResource({
    params: () => this.query(),
    stream: ({ params }) => this.api.list(params),
  });

  protected readonly paddocks = inject(PaddocksApi).optionsResource();
  protected readonly paddockOptions = computed(() =>
    this.paddocks.hasValue() ? this.paddocks.value() : [],
  );

  protected readonly compact = toSignal(
    inject(BreakpointObserver)
      .observe(COMPACT_QUERY)
      .pipe(map((state) => state.matches)),
    { requireSync: true },
  );

  protected readonly form: LivestockForm = inject(FormBuilder).nonNullable.group({
    search: '',
    paddockId: ALL_PADDOCKS,
    type: DEFAULT_QUERY.type,
    collarStatus: DEFAULT_QUERY.collarStatus,
    alertState: DEFAULT_QUERY.alertState,
    sort: DEFAULT_QUERY.sort,
  });

  /** Stays true while retrying, like the list's own failure. */
  protected readonly paddocksFailed = linkedSignal<ResourceStatus, boolean>({
    source: this.paddocks.status,
    computation: (status, previous) =>
      status === 'error' || (this.paddocks.isLoading() && (previous?.value ?? false)),
  });

  /** The last answer stays on screen while the next one loads. */
  protected readonly list = linkedSignal<ResourceStatus, LivestockList | undefined>({
    source: this.results.status,
    computation: (status, previous) => {
      if (this.results.hasValue()) {
        return this.results.value();
      }
      return status === 'error' ? undefined : previous?.value;
    },
  });

  /** Stays true while retrying, so that the Retry button and its focus are not removed. */
  protected readonly failed = linkedSignal<ResourceStatus, boolean>({
    source: this.results.status,
    computation: (status, previous) =>
      status === 'error' || (this.results.isLoading() && (previous?.value ?? false)),
  });

  protected readonly loading = this.results.isLoading;

  protected readonly view = computed(() => {
    if (this.failed()) {
      return 'error';
    }
    const list = this.list();
    // An answer with nothing on this page says nothing while another is on its way.
    if (!list || (list.items.length === 0 && (this.loading() || list.totalCount > 0))) {
      return 'loading';
    }
    if (list.totalCount > 0) {
      return 'list';
    }
    return this.filterCount() > 0 ? 'no-match' : 'no-records';
  });

  protected readonly summary = computed(() => {
    if (this.failed()) {
      return this.loading() ? 'Loading livestock…' : 'Livestock could not be loaded.';
    }
    if (this.loading()) {
      return this.list() ? 'Updating…' : 'Loading livestock…';
    }
    const total = this.list()?.totalCount ?? 0;
    const animals = total === 1 ? 'animal' : 'animals';
    return `${total.toLocaleString('en-AU')} ${animals}${this.filterCount() > 0 ? ' found' : ''}`;
  });

  constructor() {
    liveRefresh({
      resource: this.results,
      params: () => this.query(),
      fetch: (query) => this.api.list(query),
      kinds: ['records', 'alerts'],
    });
    this.followTheAddress();
    this.followTheControls();

    // A page past the end, from an old link or a narrower result, moves to the last page.
    effect(() => {
      if (!this.results.hasValue()) {
        return;
      }
      const { items, totalCount, page, pageSize } = this.results.value();
      if (items.length === 0 && totalCount > 0 && page > 1) {
        untracked(() => {
          this.commit({ page: Math.ceil(totalCount / pageSize) }, { replaceUrl: true });
        });
      }
    });

    // A successful retry removes the focused button; move focus to what it brought back.
    afterRenderEffect(() => {
      if (this.list() && this.retryRequested) {
        this.retryRequested = false;
        if (this.document.activeElement === this.document.body) {
          this.region().nativeElement.focus();
        }
      }
    });

    // Likewise for the paddock list. The filter may be folded away, so the results are the fallback.
    afterRenderEffect(() => {
      if (!this.paddocksFailed() && this.paddockRetryRequested) {
        this.paddockRetryRequested = false;
        if (this.document.activeElement === this.document.body) {
          this.filters().focusPaddock();
        }
        if (this.document.activeElement === this.document.body) {
          this.region().nativeElement.focus();
        }
      }
    });
  }

  protected retryPaddocks(): void {
    this.paddockRetryRequested = this.paddocks.reload() || this.paddockRetryRequested;
  }

  protected sortBy(sort: LivestockSort): void {
    this.commit({ sort });
  }

  protected turnPage({ pageIndex, pageSize }: PageEvent): void {
    this.commit({ page: pageSize === this.query().pageSize ? pageIndex + 1 : 1, pageSize });
  }

  protected clearFilters(): void {
    // Emitting replaces any search still waiting to be applied.
    this.form.controls.search.setValue('');
    this.commit({ paddockId: null, type: '', collarStatus: '', alertState: '' });
  }

  protected retry(): void {
    this.retryRequested = this.results.reload() || this.retryRequested;
    if (this.paddocks.status() === 'error') {
      this.paddocks.reload();
    }
  }

  private followTheAddress(): void {
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const query = parseQuery(params);
      const { search, paddockId, type, collarStatus, alertState, sort } = query;
      this.form.patchValue(
        { paddockId: paddockId ?? ALL_PADDOCKS, type, collarStatus, alertState, sort },
        silently,
      );
      // Leave the box alone if it already says this, so that typing a space is not undone.
      if (this.form.controls.search.value.trim() !== search) {
        this.form.controls.search.setValue(search, silently);
      }
      if (needsCorrection(params, query)) {
        void this.router.navigate([], {
          relativeTo: this.route,
          queryParams: toParams(query),
          replaceUrl: true,
        });
      }
    });
  }

  private followTheControls(): void {
    const { search, paddockId, type, collarStatus, alertState, sort } = this.form.controls;

    // Debounced typing. A change of address, such as Back, abandons a search not yet applied.
    search.valueChanges
      .pipe(
        switchMap(() =>
          timer(SEARCH_DEBOUNCE_MS).pipe(takeUntil(this.route.queryParamMap.pipe(skip(1)))),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        // Replaces the history entry, so that Back does not step through every search.
        this.commit({}, { replaceUrl: true });
      });

    merge(
      paddockId.valueChanges,
      type.valueChanges,
      collarStatus.valueChanges,
      alertState.valueChanges,
      sort.valueChanges,
    )
      .pipe(takeUntilDestroyed())
      .subscribe(() => {
        // A control announces its change before the group's own value is updated.
        const value = this.form.getRawValue();
        this.commit({
          paddockId: value.paddockId === ALL_PADDOCKS ? null : value.paddockId,
          type: value.type,
          collarStatus: value.collarStatus,
          alertState: value.alertState,
          sort: value.sort,
        });
      });
  }

  /**
   * Writes a query to the address, with whatever is in the search box. Anything but turning the
   * page returns to page 1, and a query already shown does nothing.
   */
  private commit(changes: Partial<LivestockQuery>, { replaceUrl = false } = {}): void {
    const current = this.query();
    const search = this.form.controls.search.value.trim();
    const page = search === current.search ? (changes.page ?? 1) : 1;
    const next: LivestockQuery = { ...current, ...changes, search, page };
    // Typing and then deleting a character must not send the reader back to page 1.
    if (sameQuery({ ...next, page: current.page }, current) && changes.page === undefined) {
      return;
    }
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toParams(next),
      replaceUrl,
    });
  }
}

const silently = { emitEvent: false };
