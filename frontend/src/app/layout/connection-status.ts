import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { ConnectionState, LiveUpdates } from '../core/live-updates';

const LABELS: Record<ConnectionState, { readonly text: string; readonly detail: string }> = {
  connecting: { text: 'Connecting', detail: 'Connecting to live updates.' },
  connected: { text: 'Live', detail: 'Live updates are on.' },
  reconnecting: {
    text: 'Reconnecting',
    detail: 'Live updates were interrupted. Reconnecting; what is shown may be out of date.',
  },
  disconnected: {
    text: 'Not live',
    detail: 'Live updates are off. Screens are still read again from time to time.',
  },
};

/** Whether changes are arriving as they happen. The words and the dot's shape both say which. */
@Component({
  selector: 'app-connection-status',
  template: `
    <span class="status" [class]="state()" [title]="label().detail" role="status">
      <span class="dot" aria-hidden="true"></span>
      <span class="pt-visually-hidden">Live updates: </span>{{ label().text }}
    </span>
  `,
  styles: `
    .status {
      display: inline-flex;
      align-items: center;
      gap: var(--pt-space-2);
      font: var(--pt-font-support);
      white-space: nowrap;
    }
    .dot {
      flex: none;
      width: 0.625rem;
      height: 0.625rem;
      border: 2px solid currentcolor;
      border-radius: 50%;
    }
    .connected .dot {
      background: currentcolor;
    }
    .disconnected .dot {
      border-radius: 0;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConnectionStatus {
  protected readonly state = inject(LiveUpdates).state;
  protected readonly label = computed(() => LABELS[this.state()]);
}
