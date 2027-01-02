import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { DashboardSummary } from '../../api/dashboard-api';
import { MetricValue } from './metric-value';

/** Active alert counts: unresolved alerts, whether or not acknowledged (BR-014). */
@Component({
  selector: 'app-alert-summary',
  imports: [MatIconModule, MetricValue, RouterLink],
  template: `
    <section>
      <div class="header">
        <h2>Active alerts</h2>
        <mat-icon svgIcon="alerts" />
      </div>
      <dl class="totals">
        @for (total of totals(); track total.label) {
          <div>
            <dt>{{ total.label }}</dt>
            <dd><app-metric-value [value]="total.value" [loading]="loading()" /></dd>
          </div>
        }
      </dl>
      <h3>By type</h3>
      <dl class="types">
        @for (type of types(); track type.label) {
          <div>
            <dt>
              <a routerLink="/alerts" [queryParams]="{ type: type.type, status: 'Active' }">{{
                type.label
              }}</a>
            </dt>
            <dd><app-metric-value [value]="type.value" [loading]="loading()" /></dd>
          </div>
        }
      </dl>
      <a class="all" routerLink="/alerts">View all alerts</a>
    </section>
  `,
  styles: `
    :host,
    section {
      display: flex;
      flex-direction: column;
      min-width: 0;
    }
    section {
      flex: 1;
      gap: var(--pt-space-4);
      padding: var(--pt-space-5);
      border: 1px solid var(--pt-border);
      border-radius: var(--pt-radius-card);
      background: var(--pt-surface);
      box-shadow: var(--pt-shadow-card);
    }
    .header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--pt-space-2);
    }
    h2,
    h3,
    dl,
    dd {
      margin: 0;
    }
    h2 {
      font: var(--pt-font-section-title);
    }
    h3,
    dt,
    mat-icon {
      color: var(--pt-text-secondary);
    }
    h3 {
      font: var(--pt-font-metric-label);
    }
    mat-icon {
      flex: none;
      width: 20px;
      height: 20px;
    }
    .totals {
      display: flex;
      flex-wrap: wrap;
      gap: var(--pt-space-3) var(--pt-space-6);
    }
    .totals dd {
      font: var(--pt-font-metric-value);
    }
    .types div {
      display: flex;
      justify-content: space-between;
      gap: var(--pt-space-3);
      padding: var(--pt-space-2) 0;
      border-top: 1px solid var(--pt-border);
    }
    .types dd {
      font-weight: 600;
    }
    a {
      display: inline-block;
      min-height: 1.5rem;
      color: var(--pt-secondary);
    }
    .all {
      align-self: flex-start;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertSummary {
  readonly summary = input<DashboardSummary>();
  readonly loading = input(false);

  protected readonly totals = computed(() => [
    { label: 'Active', value: this.summary()?.activeAlerts },
    { label: 'Unacknowledged', value: this.summary()?.unacknowledgedAlerts },
  ]);

  protected readonly types = computed(() => {
    const byType = this.summary()?.alertsByType;
    return [
      { label: 'Boundary breach', type: 'BoundaryBreach', value: byType?.boundaryBreach },
      { label: 'Low battery', type: 'LowBattery', value: byType?.lowBattery },
      { label: 'Offline collar', type: 'Offline', value: byType?.offline },
    ];
  });
}
