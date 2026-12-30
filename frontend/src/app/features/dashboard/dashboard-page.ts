import { BreakpointObserver } from '@angular/cdk/layout';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';
import { MetricCard } from './metric-card';

const MOBILE_LAYOUT_QUERY = '(max-width: 767.98px)';

const METRICS = [
  { label: 'Total livestock', icon: 'livestock' },
  { label: 'Online collars', icon: 'devices' },
  { label: 'Offline collars', icon: 'offline' },
  { label: 'Low battery', icon: 'battery' },
] as const;

const PADDOCKS = {
  heading: 'Paddock overview',
  icon: 'map',
  message: 'Paddock boundaries and livestock positions will appear here.',
} as const;

const ALERTS = {
  heading: 'Active alerts',
  icon: 'alerts',
  message: 'Alerts will be listed here once monitoring is connected.',
} as const;

@Component({
  selector: 'app-dashboard-page',
  imports: [EmptyState, MetricCard, PageHeader],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardPage {
  private readonly isMobile = toSignal(
    inject(BreakpointObserver)
      .observe(MOBILE_LAYOUT_QUERY)
      .pipe(map((state) => state.matches)),
    { requireSync: true },
  );

  protected readonly metrics = METRICS;

  /** Alerts come first on a phone. The DOM is reordered so that reading order matches. */
  protected readonly panels = computed(() =>
    this.isMobile() ? [ALERTS, PADDOCKS] : [PADDOCKS, ALERTS],
  );
}
