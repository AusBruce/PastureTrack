import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { CURRENT_RADIUS, STALE_PATH } from './markers';

/** The map's marker shapes, for the list and the legend. The words beside it carry the meaning. */
@Component({
  selector: 'app-location-shape',
  template: `
    <svg viewBox="0 0 24 24" aria-hidden="true">
      @if (stale()) {
        <path class="stale" [attr.d]="path" />
      } @else {
        <circle class="current" cx="12" cy="12" [attr.r]="radius" />
      }
    </svg>
  `,
  styles: `
    :host {
      display: inline-flex;
      flex: none;
    }
    svg {
      width: 20px;
      height: 20px;
    }
    .current {
      fill: var(--pt-primary);
    }
    .stale {
      fill: none;
      stroke: var(--pt-warning-strong);
      stroke-width: 3.5;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LocationShape {
  readonly stale = input.required<boolean>();
  protected readonly path = STALE_PATH;
  protected readonly radius = CURRENT_RADIUS;
}
