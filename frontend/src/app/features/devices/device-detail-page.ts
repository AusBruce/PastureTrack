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
import { canManageAssignments, canWriteDevices, CapabilitiesApi } from '../../api/capabilities-api';
import { DevicesApi } from '../../api/devices-api';
import { liveRefresh } from '../../core/live-refresh';
import type { ReturnFocus } from '../../shared/assignment-command';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { FarmTimePipe } from '../../shared/farm-time';
import { Failure, failureOf, recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import { BatteryLevel } from './battery-level';
import type { Saved } from './device-form';
import { parseQuery, toParams } from './device-query';

const SAVED_MESSAGES: Record<Saved['saved'], string> = {
  registered: 'Device registered.',
  updated: 'Changes saved.',
  'collar-assigned': 'Collar assigned.',
  'collar-removed': 'Collar removed.',
};

/** One collar. The address holds which one, and the list page to go back to. */
@Component({
  selector: 'app-device-detail-page',
  imports: [BatteryLevel, CollarStatusBadge, FarmTimePipe, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './device-detail-page.html',
  styleUrl: './device-detail-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceDetailPage {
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

  private readonly api = inject(DevicesApi);
  private readonly resource = this.api.detailResource(this.id);
  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly editable = computed(() => canWriteDevices(this.capabilities));

  protected readonly assignable = computed(() => canManageAssignments(this.capabilities));

  /** What a form has just saved. It travels with the navigation, so a refresh does not repeat it. */
  private readonly arrival = inject(Router).currentNavigation()?.extras.info as
    Partial<Saved & ReturnFocus> | undefined;
  /** Set until focus has gone back to the assignment actions after a cancelled change. */
  private returnFocus = this.arrival?.focus === 'assignment';
  private readonly arrivalId = this.id();

  protected readonly savedMessage = computed(() => {
    if (!this.arrival?.saved || this.id() !== this.arrivalId) {
      return '';
    }
    return SAVED_MESSAGES[this.arrival.saved];
  });

  protected readonly device = computed(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );

  protected readonly loading = this.resource.isLoading;

  /** Stays while the same collar is retried, so that Retry and its focus are not removed. */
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
    return this.failure() ?? (this.device() ? 'device' : 'loading');
  });

  protected readonly heading = computed(() => {
    switch (this.view()) {
      case 'device':
        return this.device()?.identifier ?? '';
      case 'not-found':
        return 'Device not found';
      default:
        return 'Device detail';
    }
  });

  protected readonly description = computed(() =>
    this.view() === 'not-found'
      ? 'No collar matches this address.'
      : 'One GPS collar’s health, assignment and last known location.',
  );

  protected readonly announcement = computed(() => {
    if (this.loading()) {
      return 'Loading device details.';
    }
    return this.view() === 'device' ? `${this.savedMessage()} Device details loaded.`.trim() : '';
  });

  constructor() {
    liveRefresh({
      resource: this.resource,
      params: () => this.id(),
      fetch: (id) => this.api.detail(id),
      kinds: ['records', 'alerts'],
    });
    afterRenderEffect(() => {
      const action = this.collarAction()?.nativeElement as HTMLElement | undefined;
      if (this.returnFocus && action) {
        this.returnFocus = false;
        action.focus();
      }
    });

    // A retry that succeeds, or finds no collar, removes the focused button.
    afterRenderEffect(() => {
      const view = this.view();
      if (this.retryRequested && !this.loading() && (view === 'device' || view === 'not-found')) {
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

  protected degrees(value: number): string {
    return value.toFixed(6);
  }
}
