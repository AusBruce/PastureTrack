import { DOCUMENT } from '@angular/common';
import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  linkedSignal,
  ResourceStatus,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AlertType, LivestockApi } from '../../api/livestock-api';
import { FarmTimePipe } from '../../shared/farm-time';
import { PageHeader } from '../../shared/page-header';
import { CollarStatusBadge } from './collar-status-badge';
import { parseQuery, toParams } from './livestock-query';

type Failure = 'not-found' | 'unreachable' | 'server';

const ALERT_LABELS: Record<AlertType, string> = {
  BoundaryBreach: 'Boundary breach',
  LowBattery: 'Low battery',
  Offline: 'Collar offline',
};

/** No answer at all, or a gateway saying that it got none. */
const UNREACHABLE = [0, 502, 503, 504];

/** The key in the address, or null when it cannot be an animal's. */
function toKey(text: string | null): number | null {
  const key = /^\d+$/.test(text ?? '') ? Number(text) : 0;
  return Number.isSafeInteger(key) && key > 0 ? key : null;
}

/** One animal. The address holds which one, and the list query to go back to. */
@Component({
  selector: 'app-livestock-detail-page',
  imports: [CollarStatusBadge, FarmTimePipe, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './livestock-detail-page.html',
  styleUrl: './livestock-detail-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockDetailPage {
  private readonly route = inject(ActivatedRoute);
  private readonly document = inject(DOCUMENT);
  private readonly content = viewChild.required<ElementRef<HTMLElement>>('content');
  private retryRequested = false;

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  private readonly id = computed(() => toKey(this.params().get('id')));

  /** Only what the list understands is carried back, so the link cannot lead anywhere else. */
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));

  private readonly resource = inject(LivestockApi).detailResource(this.id);

  protected readonly animal = computed(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );

  protected readonly loading = this.resource.isLoading;

  /** Stays while the same animal is retried, so that Retry and its focus are not removed. */
  private readonly failure = linkedSignal<
    { id: number | null; status: ResourceStatus },
    Failure | null
  >({
    source: () => ({ id: this.id(), status: this.resource.status() }),
    computation: ({ id, status }, previous) => {
      if (status === 'error') {
        const code = this.resource.statusCode() ?? 0;
        if (code === 404) {
          return 'not-found';
        }
        return UNREACHABLE.includes(code) ? 'unreachable' : 'server';
      }
      return this.resource.isLoading() && previous?.source.id === id ? previous.value : null;
    },
  });

  protected readonly view = computed(() => {
    if (this.id() === null) {
      return 'not-found';
    }
    return this.failure() ?? (this.animal() ? 'animal' : 'loading');
  });

  protected readonly heading = computed(() => {
    switch (this.view()) {
      case 'animal':
        return this.animal()?.identifier ?? '';
      case 'not-found':
        return 'Animal not found';
      default:
        return 'Livestock detail';
    }
  });

  protected readonly description = computed(() => {
    const animal = this.animal();
    switch (this.view()) {
      case 'animal':
        return animal ? `${animal.name ?? 'Name unavailable'} · ${animal.type}` : '';
      case 'not-found':
        return 'No livestock record matches this address.';
      default:
        return 'One animal’s record, collar, location and alerts.';
    }
  });

  protected readonly announcement = computed(() => {
    if (this.loading()) {
      return 'Loading animal details.';
    }
    return this.view() === 'animal' ? 'Animal details loaded.' : '';
  });

  protected readonly alertLabels = ALERT_LABELS;

  constructor() {
    // A retry that succeeds, or finds no animal, removes the focused button.
    afterRenderEffect(() => {
      const view = this.view();
      if (this.retryRequested && !this.loading() && (view === 'animal' || view === 'not-found')) {
        this.retryRequested = false;
        if (this.document.activeElement === this.document.body) {
          this.content().nativeElement.focus();
        }
      }
    });
  }

  protected retry(): void {
    this.retryRequested = this.resource.reload() || this.retryRequested;
  }

  protected percent(value: number): string {
    return `${value.toLocaleString('en-AU', { maximumFractionDigits: 1 })}%`;
  }

  protected degrees(value: number): string {
    return value.toFixed(6);
  }
}
