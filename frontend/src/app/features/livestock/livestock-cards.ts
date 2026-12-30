import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LivestockListItem } from '../../api/livestock-api';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { alertsOf, nameOf, paddockOf } from './livestock-labels';

/** The same page of animals for a narrow screen. */
@Component({
  selector: 'app-livestock-cards',
  imports: [CollarStatusBadge, RouterLink],
  template: `
    <ul aria-label="Livestock">
      @for (animal of animals(); track animal.id) {
        <li>
          <h2>
            <a [routerLink]="['/livestock', animal.id]" queryParamsHandling="preserve">{{
              animal.identifier
            }}</a>
          </h2>
          <dl>
            <dt>Name</dt>
            <dd>{{ nameOf(animal) }}</dd>
            <dt>Type</dt>
            <dd>{{ animal.type }}</dd>
            <dt>Paddock</dt>
            <dd>{{ paddockOf(animal) }}</dd>
            <dt>Collar status</dt>
            <dd><app-collar-status-badge [status]="animal.collarStatus" /></dd>
            <dt>Active alerts</dt>
            <dd>{{ alertsOf(animal) }}</dd>
          </dl>
        </li>
      }
    </ul>
  `,
  styles: `
    ul {
      display: grid;
      gap: var(--pt-space-3);
      margin: 0;
      padding: 0;
      list-style: none;
    }
    li {
      padding: var(--pt-space-4);
      border: 1px solid var(--pt-border);
      border-radius: var(--pt-radius-card);
      background: var(--pt-surface);
    }
    h2 {
      margin: 0 0 var(--pt-space-2);
      font: var(--pt-font-section-title);
    }
    a {
      display: inline-block;
      padding-block: var(--pt-space-2);
      color: var(--pt-secondary);
      overflow-wrap: anywhere;
    }
    dl {
      display: grid;
      grid-template-columns: auto minmax(0, 1fr);
      gap: var(--pt-space-1) var(--pt-space-3);
      margin: 0;
    }
    dt {
      color: var(--pt-text-secondary);
    }
    dd {
      margin: 0;
      overflow-wrap: anywhere;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockCards {
  readonly animals = input.required<readonly LivestockListItem[]>();

  protected readonly nameOf = nameOf;
  protected readonly paddockOf = paddockOf;
  protected readonly alertsOf = alertsOf;
}
