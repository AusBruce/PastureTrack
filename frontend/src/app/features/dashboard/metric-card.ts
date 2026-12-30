import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MetricValue } from './metric-value';

/** Colour that supports the label and figure; it never carries meaning on its own. */
export type MetricTone = 'positive' | 'attention';

/** A headline figure. Without a value it shows that none is available. */
@Component({
  selector: 'app-metric-card',
  imports: [MatIconModule, MetricValue],
  template: `
    <section [class]="tone()">
      <div class="header">
        <h2>{{ label() }}</h2>
        <mat-icon [svgIcon]="icon()" />
      </div>
      <p><app-metric-value [value]="value()" [loading]="loading()" /></p>
    </section>
  `,
  styles: `
    :host {
      display: flex;
      min-width: 0;
    }
    section {
      display: flex;
      flex: 1;
      flex-direction: column;
      justify-content: space-between;
      gap: var(--pt-space-2);
      box-sizing: border-box;
      min-height: 7rem;
      padding: var(--pt-space-4);
      border: 1px solid var(--pt-border);
      border-radius: var(--pt-radius-card);
      background: var(--pt-surface);
      box-shadow: var(--pt-shadow-card);
    }
    .header {
      display: flex;
      align-items: flex-start;
      justify-content: space-between;
      gap: var(--pt-space-2);
      color: var(--pt-text-secondary);
    }
    .positive {
      --metric-accent: var(--pt-success-strong);
    }
    .attention {
      --metric-accent: var(--pt-warning-strong);
    }
    .positive,
    .attention {
      box-shadow:
        inset 4px 0 0 var(--metric-accent),
        var(--pt-shadow-card);
    }
    .positive mat-icon,
    .attention mat-icon {
      color: var(--metric-accent);
    }
    h2 {
      min-width: 0;
      margin: 0;
      overflow-wrap: anywhere;
      font: var(--pt-font-metric-label);
    }
    mat-icon {
      flex: none;
      width: 20px;
      height: 20px;
    }
    p {
      margin: 0;
      font: var(--pt-font-metric-value);
    }
    @media (min-width: 600px) {
      section {
        min-height: 8.25rem;
        padding: var(--pt-space-5);
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MetricCard {
  readonly label = input.required<string>();
  readonly icon = input.required<string>();
  readonly value = input<number>();
  readonly loading = input(false);
  readonly tone = input<MetricTone>();
}
