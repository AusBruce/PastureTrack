import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** The number and the word carry the meaning; the bar only supports them. */
@Component({
  selector: 'app-battery-level',
  template: `
    @if (percent() === null) {
      <span class="unknown">Battery unknown</span>
    } @else {
      <span>{{ text() }}</span>
      <span class="bar" [class.low]="low()" aria-hidden="true">
        <span [style.width.%]="percent()"></span>
      </span>
      @if (low()) {
        &ngsp;<strong>Low</strong>
      }
    }
  `,
  styles: `
    :host {
      display: inline-flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--pt-space-2);
    }
    .unknown {
      color: var(--pt-text-secondary);
    }
    .bar {
      display: inline-block;
      width: 3rem;
      height: 0.5rem;
      overflow: hidden;
      border: 1px solid var(--pt-offline);
      border-radius: var(--pt-space-1);
    }
    .bar span {
      display: block;
      height: 100%;
      background: var(--pt-success-strong);
    }
    .bar.low span {
      background: var(--pt-warning-strong);
    }
    strong {
      color: var(--pt-warning-strong);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BatteryLevel {
  /** Null when no level has ever been reported. */
  readonly percent = input.required<number | null>();
  readonly low = input.required<boolean>();

  protected readonly text = computed(
    () => `${(this.percent() ?? 0).toLocaleString('en-AU', { maximumFractionDigits: 1 })}%`,
  );
}
