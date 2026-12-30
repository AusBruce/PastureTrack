import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelect, MatSelectModule } from '@angular/material/select';
import {
  ALERT_STATES,
  AlertState,
  COLLAR_STATUSES,
  CollarStatus,
  LIVESTOCK_TYPES,
  LivestockSort,
  LivestockType,
} from '../../api/livestock-api';
import { PaddockOption } from '../../api/paddocks-api';
import { COLLAR_STATUS_LABELS } from '../../shared/collar-status-badge';

export type LivestockForm = FormGroup<{
  search: FormControl<string>;
  /** `ALL_PADDOCKS` when not filtered: MatSelect treats a null option as "nothing chosen". */
  paddockId: FormControl<number>;
  type: FormControl<LivestockType | ''>;
  collarStatus: FormControl<CollarStatus | ''>;
  alertState: FormControl<AlertState | ''>;
  sort: FormControl<LivestockSort>;
}>;

export const ALL_PADDOCKS = 0;

const SORT_LABELS: Record<LivestockSort, string> = {
  identifier: 'Animal ID, A to Z',
  '-identifier': 'Animal ID, Z to A',
  name: 'Name, A to Z',
  '-name': 'Name, Z to A',
  paddock: 'Paddock, A to Z',
  '-paddock': 'Paddock, Z to A',
};

/** Search and filter controls. The page owns the form and decides what a change means. */
@Component({
  selector: 'app-livestock-filters',
  imports: [
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    ReactiveFormsModule,
  ],
  templateUrl: './livestock-filters.html',
  styleUrl: './livestock-filters.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockFilters {
  readonly form = input.required<LivestockForm>();
  readonly paddocks = input<readonly PaddockOption[]>([]);
  readonly compact = input(false);
  readonly activeCount = input(0);
  readonly cleared = output();

  private readonly paddockSelect = viewChild.required<MatSelect>('paddock');

  protected readonly expanded = signal(false);
  protected readonly hidden = computed(() => this.compact() && !this.expanded());

  protected readonly allPaddocks = ALL_PADDOCKS;
  protected readonly types = LIVESTOCK_TYPES;
  protected readonly statuses = COLLAR_STATUSES;
  protected readonly statusLabels = COLLAR_STATUS_LABELS;
  protected readonly alertStates = ALERT_STATES;
  protected readonly sorts = Object.entries(SORT_LABELS);

  focusPaddock(): void {
    this.paddockSelect().focus();
  }

  protected toggle(): void {
    this.expanded.update((open) => !open);
  }
}
