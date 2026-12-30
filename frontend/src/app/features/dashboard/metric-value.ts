import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** A figure, a placeholder while it loads, or a dash. A real zero is shown as 0. */
@Component({
  selector: 'app-metric-value',
  imports: [DecimalPipe],
  template: `
    @if (loading()) {
      <span class="skeleton" aria-hidden="true"></span>
      <span class="pt-visually-hidden">Loading</span>
    } @else if (value() !== undefined) {
      {{ value() | number }}
    } @else {
      <span aria-hidden="true">—</span>
      <span class="pt-visually-hidden">No data available</span>
    }
  `,
  styles: `
    .skeleton {
      display: inline-block;
      width: 2.5em;
      height: 0.8em;
      border-radius: var(--pt-space-1);
      background: var(--pt-border);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MetricValue {
  readonly value = input<number>();
  readonly loading = input(false);
}
