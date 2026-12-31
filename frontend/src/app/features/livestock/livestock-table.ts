import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LivestockListItem, LivestockSort } from '../../api/livestock-api';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { alertsOf, nameOf, paddockOf } from './livestock-labels';

type SortColumn = 'identifier' | 'name' | 'paddock';

/** Shows one page as the server ordered it. Headers only ask for a different order. */
@Component({
  selector: 'app-livestock-table',
  imports: [CollarStatusBadge, RouterLink],
  template: `
    <table>
      <caption class="pt-visually-hidden">
        Livestock
      </caption>
      <thead>
        <tr>
          @for (column of columns(); track column.label) {
            <th scope="col" [attr.aria-sort]="column.direction">
              @if (column.sort) {
                <button type="button" (click)="sortBy(column.sort)">
                  {{ column.label }}
                  <span aria-hidden="true">{{ column.arrow }}</span>
                </button>
              } @else {
                {{ column.label }}
              }
            </th>
          }
        </tr>
      </thead>
      <tbody>
        @for (animal of animals(); track animal.id) {
          <tr>
            <th scope="row">
              <a [routerLink]="['/livestock', animal.id]" queryParamsHandling="preserve">{{
                animal.identifier
              }}</a>
            </th>
            <td [class.missing]="!animal.name">{{ nameOf(animal) }}</td>
            <td>{{ animal.type }}</td>
            <td [class.missing]="!animal.paddockName">{{ paddockOf(animal) }}</td>
            <td><app-collar-status-badge [status]="animal.collarStatus" /></td>
            <td>{{ alertsOf(animal) }}</td>
          </tr>
        }
      </tbody>
    </table>
  `,
  styles: `
    table {
      width: 100%;
      border-collapse: collapse;
    }
    th,
    td {
      padding: var(--pt-space-3);
      border-bottom: 1px solid var(--pt-border);
      text-align: left;
    }
    thead th {
      color: var(--pt-text-secondary);
      font: var(--pt-font-metric-label);
    }
    tbody th {
      font-weight: 600;
      white-space: nowrap;
    }
    button {
      min-height: 2.75rem;
      padding: 0;
      border: 0;
      background: none;
      color: inherit;
      font: inherit;
      cursor: pointer;
    }
    a {
      display: inline-block;
      padding-block: var(--pt-space-1);
      color: var(--pt-secondary);
    }
    .missing {
      color: var(--pt-text-secondary);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockTable {
  readonly animals = input.required<readonly LivestockListItem[]>();
  readonly sort = input.required<LivestockSort>();
  readonly sortChange = output<LivestockSort>();

  protected readonly nameOf = nameOf;
  protected readonly paddockOf = paddockOf;
  protected readonly alertsOf = alertsOf;

  protected readonly columns = computed(() => {
    const sort = this.sort();
    const column = (label: string, key?: SortColumn) => {
      const ascending = sort === key;
      const descending = key !== undefined && sort === `-${key}`;
      return {
        label,
        sort: key,
        direction: ascending ? 'ascending' : descending ? 'descending' : null,
        arrow: ascending ? '↑' : descending ? '↓' : '↕',
      };
    };
    return [
      column('Animal ID', 'identifier'),
      column('Name', 'name'),
      column('Type'),
      column('Paddock', 'paddock'),
      column('Collar status'),
      column('Active alerts'),
    ];
  });

  /** A new column starts ascending; the current one reverses. */
  protected sortBy(column: SortColumn): void {
    this.sortChange.emit(this.sort() === column ? `-${column}` : column);
  }
}
