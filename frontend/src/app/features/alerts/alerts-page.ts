import { BreakpointObserver } from '@angular/cdk/layout';
import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  linkedSignal,
  ResourceStatus,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  catchError,
  EMPTY,
  exhaustMap,
  filter,
  finalize,
  map,
  Observable,
  Subject,
  switchMap,
  tap,
} from 'rxjs';
import {
  Alert,
  ALERT_PAGE_SIZES,
  ALERT_STATUS_FILTERS,
  ALERT_TYPES,
  AlertList,
  AlertQuery,
  AlertsApi,
  AlertType,
} from '../../api/alerts-api';
import { CapabilitiesApi, canAcknowledgeAlerts } from '../../api/capabilities-api';
import { liveRefresh } from '../../core/live-refresh';
import { ConfirmData, ConfirmDialog } from '../../shared/confirm-dialog';
import { FarmTimePipe } from '../../shared/farm-time';
import { PageHeader } from '../../shared/page-header';
import { DEFAULT_QUERY, needsCorrection, parseQuery, sameQuery, toParams } from './alert-query';

const COMPACT_QUERY = '(max-width: 899.98px)';

const TYPE_LABELS: Record<AlertType, string> = {
  BoundaryBreach: 'Boundary breach',
  LowBattery: 'Low battery',
  Offline: 'Collar offline',
};

/**
 * Every alert, newest first (FR-013). The address holds the filters and page. The list is read again
 * when alerts are announced, so one raised or resolved elsewhere appears without a reload.
 */
@Component({
  selector: 'app-alerts-page',
  imports: [
    FarmTimePipe,
    MatButtonModule,
    MatFormFieldModule,
    MatPaginatorModule,
    MatSelectModule,
    NgTemplateOutlet,
    PageHeader,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './alerts-page.html',
  styleUrl: './alerts-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertsPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(AlertsApi);
  private readonly dialog = inject(MatDialog);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly region = viewChild.required<ElementRef<HTMLElement>>('region');

  protected readonly pageSizes = [...ALERT_PAGE_SIZES];
  protected readonly types = ALERT_TYPES;
  protected readonly statuses = ALERT_STATUS_FILTERS;
  protected readonly typeLabels = TYPE_LABELS;

  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly query = computed(() => parseQuery(this.params()), { equal: sameQuery });
  protected readonly filtered = computed(() => !!(this.query().type || this.query().status));

  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly canAcknowledge = computed(() => canAcknowledgeAlerts(this.capabilities));
  protected readonly readOnly = computed(
    () => this.capabilities.hasValue() && !canAcknowledgeAlerts(this.capabilities),
  );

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

  protected readonly form = inject(FormBuilder).nonNullable.group({
    type: DEFAULT_QUERY.type,
    status: DEFAULT_QUERY.status,
  });

  /** The last answer stays on screen while the next one loads. */
  protected readonly list = linkedSignal<ResourceStatus, AlertList | undefined>({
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
  protected readonly outdated: ReturnType<typeof liveRefresh>;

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

  /** Announced only when it changes, so that a refresh with nothing new is silent. */
  protected readonly summary = computed(() => {
    if (this.failed()) {
      return this.loading() ? 'Loading alerts…' : 'Alerts could not be loaded.';
    }
    if (this.loading()) {
      return this.list() ? 'Updating…' : 'Loading alerts…';
    }
    const total = this.list()?.totalCount ?? 0;
    return `${total.toLocaleString('en-AU')} ${total === 1 ? 'alert' : 'alerts'}${this.filtered() ? ' found' : ''}`;
  });

  /** The alert being acknowledged, until the server answers. */
  protected readonly pending = signal<number | null>(null);
  /** What the last acknowledgement came to. */
  protected readonly notice = signal('');
  protected readonly problem = signal('');
  private readonly acknowledgements = new Subject<Alert>();

  constructor() {
    this.outdated = liveRefresh({
      resource: this.results,
      params: () => this.query(),
      fetch: (query) => this.api.list(query),
      kinds: ['alerts'],
    });

    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const query = parseQuery(params);
      this.form.setValue({ type: query.type, status: query.status }, { emitEvent: false });
      this.problem.set('');
      this.notice.set('');
      if (needsCorrection(params, query)) {
        this.go(query, true);
      }
    });
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.go({ ...this.query(), ...this.form.getRawValue(), page: 1 });
    });

    // One at a time, confirmation included: a second press while either is open does nothing.
    this.acknowledgements
      .pipe(
        exhaustMap((alert) => this.confirmAndAcknowledge(alert)),
        takeUntilDestroyed(),
      )
      .subscribe();

    // A page past the end, from an old link or after alerts changed, moves to the last page.
    effect(() => {
      if (!this.results.hasValue()) {
        return;
      }
      const { items, totalCount, page, pageSize } = this.results.value();
      if (items.length === 0 && totalCount > 0 && page > 1) {
        untracked(() => {
          this.go({ ...this.query(), page: Math.ceil(totalCount / pageSize) }, true);
        });
      }
    });
  }

  protected acknowledge(alert: Alert): void {
    this.acknowledgements.next(alert);
  }

  /** What an alert is about, as its button and dialog name it. */
  protected describe(alert: Alert): string {
    return `${TYPE_LABELS[alert.type].toLowerCase()} for ${alert.subject.identifier}`;
  }

  protected subjectLink(alert: Alert): (string | number)[] {
    return [alert.subject.kind === 'Livestock' ? '/livestock' : '/devices', alert.subject.id];
  }

  protected clearFilters(): void {
    this.go({ ...this.query(), type: '', status: '', page: 1 });
    this.region().nativeElement.focus();
  }

  protected turnPage({ pageIndex, pageSize }: PageEvent): void {
    const page = pageSize === this.query().pageSize ? pageIndex + 1 : 1;
    this.go({ ...this.query(), page, pageSize });
  }

  protected retry(): void {
    this.results.reload();
    this.region().nativeElement.focus();
  }

  private go(query: AlertQuery, replaceUrl = false): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toParams(query),
      replaceUrl,
    });
  }

  private confirmAndAcknowledge(alert: Alert): Observable<unknown> {
    const data: ConfirmData = {
      title: 'Acknowledge this alert?',
      lines: [
        `This records that you have seen the ${this.describe(alert)}.`,
        'It does not resolve it: the alert stays active until its condition clears.',
      ],
      confirm: 'Acknowledge',
    };
    return this.dialog
      .open<ConfirmDialog, ConfirmData, boolean>(ConfirmDialog, { data })
      .afterClosed()
      .pipe(
        filter((confirmed) => confirmed === true),
        switchMap(() => {
          this.pending.set(alert.id);
          this.problem.set('');
          this.notice.set('');
          const sentWith = this.shown();
          return this.api.acknowledge(alert.id).pipe(
            tap((saved) => {
              this.acknowledged(saved, sentWith);
            }),
            catchError((error: unknown) => {
              this.refused(error, alert);
              return EMPTY;
            }),
            finalize(() => {
              this.pending.set(null);
            }),
          );
        }),
      );
  }

  private shown(): AlertList | undefined {
    return this.results.hasValue() ? this.results.value() : undefined;
  }

  /**
   * The answer is put in the list only if that has not changed since the request was sent. A list
   * read meanwhile may already say more, such as that the alert has since resolved, so it is read
   * again instead.
   */
  private acknowledged(saved: Alert, sentWith: AlertList | undefined): void {
    const list = this.shown();
    const unchanged = !!list && list === sentWith && !this.results.isLoading();
    const now = unchanged ? saved : (list?.items.find((item) => item.id === saved.id) ?? saved);
    this.notice.set(
      `Acknowledged the ${this.describe(saved)}.` +
        (now.status === 'Resolved' ? '' : ' It stays active until its condition clears.'),
    );
    if (unchanged) {
      this.results.set({
        ...list,
        items: list.items.map((item) => (item.id === saved.id ? saved : item)),
      });
    }
    // Under the Open filter it no longer belongs in the list.
    if (!unchanged || this.query().status === 'Open') {
      this.results.reload();
    }
    this.focusAlert(this.query().status === 'Open' ? null : saved.id);
  }

  private refused(error: unknown, alert: Alert): void {
    const status = error instanceof HttpErrorResponse ? error.status : 0;
    const what = this.describe(alert);
    this.problem.set(
      status === 409
        ? `The ${what} had already resolved, so it could not be acknowledged.`
        : status === 404
          ? `The ${what} no longer exists.`
          : status === 403 || status === 405
            ? 'Alerts cannot be acknowledged on this server.'
            : `We could not confirm that the ${what} was acknowledged. ` +
              'The list has been read again to show what was saved.',
    );
    this.results.reload();
    this.focusAlert(alert.id);
  }

  /** The button that was pressed is gone or may be; focus stays with what it was about. */
  private focusAlert(id: number | null): void {
    afterNextRender(
      () => {
        const link =
          id === null
            ? null
            : this.element.nativeElement.querySelector<HTMLElement>(
                `[data-alert="${id.toString()}"] a`,
              );
        const target = link ?? this.region().nativeElement;
        // Only if nothing else has taken it meanwhile.
        const active = this.document.activeElement;
        if (
          !active ||
          active === this.document.body ||
          this.region().nativeElement.contains(active)
        ) {
          target.focus();
        }
      },
      { injector: this.injector },
    );
  }
}
