import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

/** A titled surface for content that has no data to show yet (NFR-004). */
@Component({
  selector: 'app-empty-state',
  imports: [MatIconModule],
  template: `
    <section>
      <h2>{{ heading() }}</h2>
      <div class="body">
        <mat-icon [svgIcon]="icon()" />
        <p>{{ message() }}</p>
        <ng-content />
      </div>
    </section>
  `,
  styles: `
    :host,
    section {
      display: flex;
      flex-direction: column;
    }
    section {
      flex: 1;
      padding: var(--pt-space-5);
      border: 1px solid var(--pt-border);
      border-radius: var(--pt-radius-card);
      background: var(--pt-surface);
      box-shadow: var(--pt-shadow-card);
    }
    h2 {
      margin: 0;
      font: var(--pt-font-section-title);
    }
    .body {
      display: flex;
      flex: 1;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: var(--pt-space-2);
      padding: var(--pt-space-4) 0 0;
      color: var(--pt-text-secondary);
      text-align: center;
    }
    mat-icon {
      width: 32px;
      height: 32px;
    }
    p {
      max-width: 36ch;
      margin: 0;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmptyState {
  readonly heading = input.required<string>();
  readonly message = input.required<string>();
  readonly icon = input.required<string>();
}
