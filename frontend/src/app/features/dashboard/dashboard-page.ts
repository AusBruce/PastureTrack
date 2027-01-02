import { BreakpointObserver } from '@angular/cdk/layout';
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
import { RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { DashboardApi } from '../../api/dashboard-api';
import { liveRefresh } from '../../core/live-refresh';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';
import { AlertSummary } from './alert-summary';
import { MetricCard, MetricTone } from './metric-card';
import { MetricValue } from './metric-value';

const MOBILE_LAYOUT_QUERY = '(max-width: 767.98px)';

type CollarTones = Readonly<Record<'online' | 'offline' | 'lowBattery', MetricTone | undefined>>;

@Component({
  selector: 'app-dashboard-page',
  imports: [
    AlertSummary,
    EmptyState,
    MatButtonModule,
    MetricCard,
    MetricValue,
    PageHeader,
    RouterLink,
  ],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardPage {
  private readonly document = inject(DOCUMENT);
  private readonly figures = viewChild.required<ElementRef<HTMLElement>>('figures');
  private retryRequested = false;

  /** The one request behind every figure on the page. */
  private readonly api = inject(DashboardApi);
  private readonly resource = this.api.summaryResource();

  /** Set when the figures shown could not be brought up to date. */
  protected readonly outdated = liveRefresh({
    resource: this.resource,
    params: () => true,
    fetch: () => this.api.summary(),
    kinds: ['records', 'alerts'],
  });

  private readonly isMobile = toSignal(
    inject(BreakpointObserver)
      .observe(MOBILE_LAYOUT_QUERY)
      .pipe(map((state) => state.matches)),
    { requireSync: true },
  );

  /** Undefined while loading or after a failure, so that neither can look like zero. */
  protected readonly summary = computed(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );

  /** Stays true while retrying, so that the Retry button and its focus are not removed. */
  protected readonly failed = linkedSignal<ResourceStatus, boolean>({
    source: this.resource.status,
    computation: (status, previous) =>
      status === 'error' || (this.resource.isLoading() && (previous?.value ?? false)),
  });

  protected readonly retrying = computed(() => this.failed() && this.resource.isLoading());
  protected readonly loading = computed(() => this.resource.isLoading() && !this.failed());

  protected readonly health = computed(() => this.summary()?.deviceHealth);

  /** A count of nothing needs no attention. The thresholds themselves belong to the API. */
  protected readonly tones = computed<CollarTones>(() => {
    const health = this.health();
    const attention = (count = 0) => (count > 0 ? 'attention' : undefined);
    return {
      online: health && health.online > 0 ? 'positive' : undefined,
      offline: attention(health?.offline),
      lowBattery: attention(health?.lowBattery),
    };
  });

  protected readonly isEmpty = computed(() => {
    const summary = this.summary();
    return (
      summary?.totalLivestock === 0 &&
      summary.activeAlerts === 0 &&
      summary.deviceHealth.totalDevices === 0
    );
  });

  protected readonly announcement = computed(() => {
    if (this.resource.isLoading()) {
      return 'Loading dashboard figures.';
    }
    return this.failed() ? 'Dashboard figures are unavailable.' : 'Dashboard figures loaded.';
  });

  /** Alerts come first on a phone. The DOM is reordered so that reading order matches. */
  protected readonly panels = computed(() =>
    this.isMobile() ? (['alerts', 'paddocks'] as const) : (['paddocks', 'alerts'] as const),
  );

  constructor() {
    // A successful retry removes the focused button; move focus to what it brought back.
    afterRenderEffect(() => {
      if (this.summary() && this.retryRequested) {
        this.retryRequested = false;
        if (this.document.activeElement === this.document.body) {
          this.figures().nativeElement.focus();
        }
      }
    });
  }

  protected retry(): void {
    this.retryRequested = this.resource.reload() || this.retryRequested;
  }
}
