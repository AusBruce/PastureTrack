import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

/** A headline figure. Until data is connected it shows that no value is available. */
@Component({
  selector: 'app-metric-card',
  imports: [MatIconModule],
  template: `
    <section>
      <div class="header">
        <h2>{{ label() }}</h2>
        <mat-icon [svgIcon]="icon()" />
      </div>
      <p>
        <span aria-hidden="true">—</span>
        <span class="pt-visually-hidden">No data available</span>
      </p>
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
}
