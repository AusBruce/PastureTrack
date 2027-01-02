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
import { MatButtonModule } from '@angular/material/button';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { canWriteDevices, CapabilitiesApi } from '../../api/capabilities-api';
import { DEVICE_PAGE_SIZES, DeviceList, DeviceQuery, DevicesApi } from '../../api/devices-api';
import { liveRefresh } from '../../core/live-refresh';
import { PageHeader } from '../../shared/page-header';
import { DeviceCards } from './device-cards';
import { needsCorrection, parseQuery, sameQuery, toParams } from './device-query';
import { DeviceTable } from './device-table';

const COMPACT_QUERY = '(max-width: 767.98px)';

/** The address holds the page, so refresh, Back, Forward and shared links all behave alike. */
@Component({
  selector: 'app-devices-page',
  imports: [DeviceCards, DeviceTable, MatButtonModule, MatPaginatorModule, PageHeader, RouterLink],
  templateUrl: './devices-page.html',
  styleUrl: './devices-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DevicesPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(DevicesApi);
  private readonly document = inject(DOCUMENT);
  private readonly region = viewChild.required<ElementRef<HTMLElement>>('region');
  private retryRequested = false;

  protected readonly pageSizes = [...DEVICE_PAGE_SIZES];

  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly query = computed(() => parseQuery(this.params()), { equal: sameQuery });
  protected readonly listParams = computed(() => toParams(this.query()));

  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly canRegister = computed(() => canWriteDevices(this.capabilities));

  /** A new query cancels the request for the old one, so a late answer cannot replace a newer one. */
  private readonly results = rxResource({
    params: () => this.query(),
    stream: ({ params }) => this.api.list(params),
  });

  protected readonly compact = toSignal(
    inject(BreakpointObserver)
      .observe(COMPACT_QUERY)
      .pipe(map((state) => state.matches)),
    { requireSync: true },
  );

  /** The last answer stays on screen while the next one loads. */
  protected readonly list = linkedSignal<ResourceStatus, DeviceList | undefined>({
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
    return list.totalCount > 0 ? 'list' : 'empty';
  });

  protected readonly summary = computed(() => {
    if (this.failed()) {
      return this.loading() ? 'Loading devices…' : 'Devices could not be loaded.';
    }
    if (this.loading()) {
      return this.list() ? 'Updating…' : 'Loading devices…';
    }
    const total = this.list()?.totalCount ?? 0;
    return `${total.toLocaleString('en-AU')} ${total === 1 ? 'collar' : 'collars'}`;
  });

  constructor() {
    liveRefresh({
      resource: this.results,
      params: () => this.query(),
      fetch: (query) => this.api.list(query),
      kinds: ['records', 'alerts'],
    });
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const query = parseQuery(params);
      if (needsCorrection(params, query)) {
        this.go(query, true);
      }
    });

    // A page past the end, from an old link, moves to the last page.
    effect(() => {
      if (!this.results.hasValue()) {
        return;
      }
      const { items, totalCount, page, pageSize } = this.results.value();
      if (items.length === 0 && totalCount > 0 && page > 1) {
        untracked(() => {
          this.go({ page: Math.ceil(totalCount / pageSize), pageSize }, true);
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
  }

  protected turnPage({ pageIndex, pageSize }: PageEvent): void {
    this.go({ page: pageSize === this.query().pageSize ? pageIndex + 1 : 1, pageSize });
  }

  protected retry(): void {
    this.retryRequested = this.results.reload() || this.retryRequested;
  }

  private go(query: DeviceQuery, replaceUrl = false): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toParams(query),
      replaceUrl,
    });
  }
}
