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
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  canManageAssignments,
  canWriteLivestock,
  CapabilitiesApi,
} from '../../api/capabilities-api';
import { AlertType, LivestockApi } from '../../api/livestock-api';
import type { ReturnFocus } from '../../shared/assignment-command';
import { FarmTimePipe } from '../../shared/farm-time';
import { Failure, failureOf, recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { parseQuery, toParams } from './livestock-query';
import type { Saved } from './livestock-register-page';

const ALERT_LABELS: Record<AlertType, string> = {
  BoundaryBreach: 'Boundary breach',
  LowBattery: 'Low battery',
  Offline: 'Collar offline',
};

const SAVED_MESSAGES: Record<Saved['saved'], string> = {
  registered: 'Animal registered.',
  updated: 'Changes saved.',
  'collar-assigned': 'Collar assigned.',
  'collar-replaced': 'Collar replaced.',
  'collar-removed': 'Collar removed.',
};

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
  private readonly collarAction = viewChild('collarAction', { read: ElementRef<HTMLElement> });
  private retryRequested = false;

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  private readonly id = computed(() => recordKey(this.params().get('id')));

  /** Only what the list understands is carried back, so the link cannot lead anywhere else. */
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));

  private readonly resource = inject(LivestockApi).detailResource(this.id);
  private readonly capabilities = inject(CapabilitiesApi).resource();

  /** What a form has just saved. It travels with the navigation, so a refresh does not repeat it. */
  private readonly arrival = inject(Router).currentNavigation()?.extras.info as
    Partial<Saved & ReturnFocus> | undefined;
  /** Set until focus has gone back to the collar actions after a cancelled change. */
  private returnFocus = this.arrival?.focus === 'assignment';
  private readonly arrivalId = this.id();

  protected readonly savedMessage = computed(() => {
    if (!this.arrival?.saved || this.id() !== this.arrivalId) {
      return '';
    }
    return SAVED_MESSAGES[this.arrival.saved];
  });

  protected readonly editable = computed(
    () => canWriteLivestock(this.capabilities) && this.animal()?.archivedAt === null,
  );

  protected readonly assignable = computed(
    () => canManageAssignments(this.capabilities) && this.animal()?.archivedAt === null,
  );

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
        return failureOf(this.resource.statusCode());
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
    return this.view() === 'animal' ? `${this.savedMessage()} Animal details loaded.`.trim() : '';
  });

  protected readonly alertLabels = ALERT_LABELS;

  constructor() {
    afterRenderEffect(() => {
      const action = this.collarAction()?.nativeElement as HTMLElement | undefined;
      if (this.returnFocus && action) {
        this.returnFocus = false;
        action.focus();
      }
    });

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
