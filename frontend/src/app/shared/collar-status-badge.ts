import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { CollarStatus } from '../api/livestock-api';

export const COLLAR_STATUS_LABELS: Record<CollarStatus, string> = {
  Online: 'Online',
  Offline: 'Offline',
  AwaitingFirstSignal: 'Awaiting first signal',
  Unassigned: 'No collar assigned',
};

/** The words carry the status; the dot's colour only supports them. */
@Component({
  selector: 'app-collar-status-badge',
  template: `<span class="dot" [class]="status()" aria-hidden="true"></span>{{ labels[status()] }}`,
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: var(--pt-space-2);
    }
    .dot {
      flex: none;
      width: 0.625rem;
      height: 0.625rem;
      border: 2px solid var(--pt-offline);
      border-radius: 50%;
    }
    .Online {
      border-color: var(--pt-success-strong);
      background: var(--pt-success-strong);
    }
    .Offline {
      border-color: var(--pt-warning-strong);
      background: var(--pt-warning-strong);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CollarStatusBadge {
  readonly status = input.required<CollarStatus>();
  protected readonly labels = COLLAR_STATUS_LABELS;
}
