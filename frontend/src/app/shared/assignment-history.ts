import { BreakpointObserver } from '@angular/cdk/layout';
import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  linkedSignal,
  ResourceStatus,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { AssignmentHistory, AssignmentsApi, HistorySubjectKind } from '../api/assignments-api';
import { FarmTimePipe } from './farm-time';
import { PageHeader } from './page-header';

export const HISTORY_PAGE_SIZE = 10;
const COMPACT_QUERY = '(max-width: 767.98px)';

/** Only a whole number from 1 counts; anything else is the first page. */
const pageOf = (value: string | null): number => {
  const text = value ?? '';
  return /^[1-9]\d{0,5}$/.test(text) ? Number(text) : 1;
};

/**
 * The collar assignments of one animal or one collar, read only (FR-023). The other party of each
 * entry is linked. The address holds the page, beside whatever the list it came from needs.
 */
@Component({
  selector: 'app-assignment-history',
  imports: [
    FarmTimePipe,
    MatButtonModule,
    MatPaginatorModule,
    NgTemplateOutlet,
    PageHeader,
    RouterLink,
  ],
  templateUrl: './assignment-history.html',
  styleUrl: './assignment-history.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AssignmentHistoryView {
  readonly kind = input.required<HistorySubjectKind>();
  /** Null when the address names no record. */
  readonly subjectId = input.required<number | null>();
  /** The list query to carry back to the record's page. */
  readonly listParams = input.required<Params>();

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(AssignmentsApi);
  private readonly document = inject(DOCUMENT);
  private readonly region = viewChild.required<ElementRef<HTMLElement>>('region');
  private retryRequested = false;

  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly page = computed(() => pageOf(this.queryParams().get('historyPage')));

  /** A new record or page cancels the request for the old one. */
  private readonly results = rxResource({
    params: () => {
      const id = this.subjectId();
      return id === null ? undefined : { kind: this.kind(), id, page: this.page() };
    },
    stream: ({ params }) =>
      this.api.history(params.kind, params.id, params.page, HISTORY_PAGE_SIZE),
  });

  protected readonly loading = this.results.isLoading;

  /** The last answer about this record stays on screen while another page loads. */
  protected readonly history = linkedSignal<
    { status: ResourceStatus; key: string },
    AssignmentHistory | undefined
  >({
    source: () => ({
      status: this.results.status(),
      key: `${this.kind()}/${String(this.subjectId())}`,
    }),
    computation: ({ status, key }, previous) => {
      if (this.results.hasValue()) {
        return this.results.value();
      }
      return status === 'error' || previous?.source.key !== key ? undefined : previous.value;
    },
  });

  /** Stays while retrying, so that the Retry button and its focus are not removed. */
  private readonly failure = linkedSignal<ResourceStatus, 'not-found' | 'error' | null>({
    source: this.results.status,
    computation: (status, previous) => {
      if (status === 'error') {
        const error = this.results.error();
        return error instanceof HttpErrorResponse && error.status === 404 ? 'not-found' : 'error';
      }
      return this.results.isLoading() ? (previous?.value ?? null) : null;
    },
  });

  protected readonly view = computed(() => {
    if (this.subjectId() === null) {
      return 'not-found';
    }
    const failure = this.failure();
    if (failure) {
      return failure;
    }
    const history = this.history();
    if (!history || (history.items.length === 0 && (this.loading() || history.totalCount > 0))) {
      return 'loading';
    }
    return history.totalCount > 0 ? 'list' : 'empty';
  });

  protected readonly compact = toSignal(
    inject(BreakpointObserver)
      .observe(COMPACT_QUERY)
      .pipe(map((state) => state.matches)),
    { requireSync: true },
  );

  protected readonly heading = computed(() =>
    this.kind() === 'livestock' ? 'Collar history' : 'Assignment history',
  );

  protected readonly description = computed(() => {
    const subject = this.history()?.subject;
    if (subject) {
      const unnamed = this.kind() === 'livestock' ? 'Name unavailable' : 'No label';
      return `${subject.identifier} · ${subject.name ?? unnamed}`;
    }
    return this.kind() === 'livestock'
      ? 'Which collars one animal has worn.'
      : 'Which animals have worn one collar.';
  });

  protected readonly backLink = computed(() => {
    const base = this.kind() === 'livestock' ? '/livestock' : '/devices';
    const id = this.subjectId();
    return id === null ? [base] : [base, id];
  });

  protected readonly backLabel = computed(() => {
    if (this.subjectId() === null) {
      return this.kind() === 'livestock' ? 'Back to livestock' : 'Back to devices';
    }
    return this.kind() === 'livestock' ? 'Back to the animal' : 'Back to the device';
  });

  protected readonly otherHeading = computed(() =>
    this.kind() === 'livestock' ? 'Collar' : 'Animal',
  );

  /** Each period with its other party: the collar an animal wore, or who wore a collar. */
  protected readonly rows = computed(() => {
    const livestock = this.kind() === 'livestock';
    return (this.history()?.items ?? []).map((period) => ({
      ...period,
      other: livestock
        ? {
            link: ['/devices', period.deviceId],
            identifier: period.deviceIdentifier,
            name: period.deviceLabel ?? 'No label',
          }
        : {
            link: ['/livestock', period.livestockId],
            identifier: period.livestockIdentifier,
            name: period.livestockName ?? 'Name unavailable',
          },
    }));
  });

  protected readonly summary = computed(() => {
    if (this.view() === 'loading') {
      return 'Loading history…';
    }
    if (this.view() === 'error') {
      return this.loading() ? 'Loading history…' : 'History could not be loaded.';
    }
    if (this.view() === 'not-found') {
      return '';
    }
    if (this.loading()) {
      return 'Updating…';
    }
    const total = this.history()?.totalCount ?? 0;
    return `${total.toLocaleString('en-AU')} ${total === 1 ? 'assignment' : 'assignments'}`;
  });

  constructor() {
    // A page past the end, from an old link, moves to the last page.
    effect(() => {
      if (!this.results.hasValue()) {
        return;
      }
      const { items, totalCount, page, pageSize } = this.results.value();
      if (items.length === 0 && totalCount > 0 && page > 1) {
        untracked(() => {
          this.go(Math.ceil(totalCount / pageSize), true);
        });
      }
    });

    // A successful retry removes the focused button; move focus to what it brought back.
    afterRenderEffect(() => {
      if (this.history() && this.retryRequested) {
        this.retryRequested = false;
        if (this.document.activeElement === this.document.body) {
          this.region().nativeElement.focus();
        }
      }
    });
  }

  protected turnPage({ pageIndex }: PageEvent): void {
    this.go(pageIndex + 1);
  }

  protected retry(): void {
    this.retryRequested = this.results.reload() || this.retryRequested;
  }

  private go(page: number, replaceUrl = false): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { historyPage: page > 1 ? page : null },
      queryParamsHandling: 'merge',
      replaceUrl,
    });
  }
}
