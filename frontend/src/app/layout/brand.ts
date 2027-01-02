import { ChangeDetectionStrategy, Component } from '@angular/core';

/** The PastureTrack mark (contoured paddocks under a sun) and wordmark, for dark backgrounds. */
@Component({
  selector: 'app-brand',
  template: `
    <svg viewBox="0 0 32 32" width="32" height="32" aria-hidden="true" focusable="false">
      <rect width="32" height="32" rx="8" fill="var(--pt-accent)" />
      <circle cx="23" cy="9" r="3" fill="var(--pt-primary)" />
      <g fill="none" stroke="var(--pt-primary)" stroke-width="2.4" stroke-linecap="round">
        <path d="M5 17c5-5 12-5 22 1" />
        <path d="M5 22c6-4 13-3 22 2" />
        <path d="M9 27c4-2 9-1.500 13 .5" />
      </g>
    </svg>
    <span class="name">Pasture<span class="accent">Track</span></span>
  `,
  styles: `
    :host {
      display: inline-flex;
      // Where there is no room for the name beside the mark, it wraps out of sight and stays in
      // the accessible text. This holds for any font rendering and any neighbour's width.
      flex-wrap: wrap;
      align-content: flex-start;
      align-items: center;
      gap: var(--pt-space-3);
      min-width: 2rem;
      height: 2rem;
      overflow: hidden;
      color: var(--pt-on-primary);
      font: 700 1.125rem/1 var(--pt-font-family);
    }
    .name {
      line-height: 2rem;
    }
    .accent {
      color: var(--pt-accent);
    }
    // Smaller on the narrowest phones, so that the name still fits while updates are live.
    @media (max-width: 359.98px) {
      :host {
        gap: var(--pt-space-2);
        min-width: 24px;
        font-size: 1rem;
      }
      svg {
        width: 24px;
        height: 24px;
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Brand {}
