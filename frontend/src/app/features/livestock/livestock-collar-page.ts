import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { distinctUntilChanged, from, map, switchMap } from 'rxjs';
import { AssignmentsApi } from '../../api/assignments-api';
import { canManageAssignments, CapabilitiesApi } from '../../api/capabilities-api';
import { DeviceListItem, DevicesApi } from '../../api/devices-api';
import { LivestockApi } from '../../api/livestock-api';
import { assignmentCommand, pageState, ReturnFocus } from '../../shared/assignment-command';
import { AssignmentProblem } from '../../shared/assignment-problem';
import { COLLAR_STATUS_LABELS } from '../../shared/collar-status-badge';
import { recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import {
  PICKER_PAGE_SIZE,
  PickerItem,
  pickerState,
  RecordPicker,
} from '../../shared/record-picker';
import { parseQuery, toParams } from './livestock-query';
import type { Saved } from './livestock-register-page';

interface CollarChoice extends PickerItem {
  readonly identifier: string;
  readonly label: string | null;
}

/** What the user is asked to confirm. The command is built from this and nothing newer. */
interface Review {
  readonly animalId: number;
  readonly current: {
    readonly assignmentId: number;
    readonly identifier: string;
    readonly label: string | null;
  } | null;
  readonly collar: CollarChoice;
}

const toChoice = (collar: DeviceListItem): CollarChoice => ({
  id: collar.id,
  identifier: collar.identifier,
  label: collar.label,
  title: collar.identifier,
  details: [
    collar.label ?? 'No label',
    COLLAR_STATUS_LABELS[collar.connectivity],
    collar.batteryPercent === null
      ? 'Battery unknown'
      : `Battery ${collar.batteryPercent.toLocaleString('en-AU', { maximumFractionDigits: 1 })}%${collar.isLowBattery ? ', low' : ''}`,
  ],
});

/**
 * Puts an unassigned collar on one animal, or in place of the one it wears. Which of the two is
 * fixed by the address, so that an assignment never turns into a replacement unnoticed.
 */
@Component({
  selector: 'app-livestock-collar-page',
  imports: [AssignmentProblem, MatButtonModule, PageHeader, RecordPicker, RouterLink],
  templateUrl: './livestock-collar-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockCollarPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(AssignmentsApi);
  private readonly devices = inject(DevicesApi);
  private readonly injector = inject(Injector);
  private readonly content = viewChild.required<ElementRef<HTMLElement>>('content');
  private readonly reviewHeading = viewChild<ElementRef<HTMLElement>>('reviewHeading');
  private readonly reviewButton = viewChild('reviewButton', { read: ElementRef<HTMLElement> });

  protected readonly replacing = this.route.snapshot.data['mode'] === 'replace';

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));
  protected readonly detailLink = computed(() => {
    const id = this.id();
    return id === null ? ['/livestock'] : ['/livestock', id];
  });

  protected readonly record = inject(LivestockApi).detailResource(this.id);
  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = pageState(this.id, this.record, this.capabilities, () =>
    canManageAssignments(this.capabilities),
  );
  protected readonly animal = computed(() =>
    this.record.hasValue() ? this.record.value() : undefined,
  );

  protected readonly candidates = pickerState(
    (search, page) =>
      this.devices
        .list({ search, assignment: 'Unassigned', page, pageSize: PICKER_PAGE_SIZE })
        .pipe(map((list) => ({ items: list.items.map(toChoice), totalCount: list.totalCount }))),
    () => {
      const animal = this.view() === 'ready' ? this.animal() : undefined;
      // Replacing needs a collar to replace, and assigning needs there to be none.
      return !!animal && !animal.archivedAt && !!animal.collar === this.replacing;
    },
  );

  protected readonly review = signal<Review | null>(null);
  protected readonly command = assignmentCommand(() => {
    this.review.set(null);
    this.record.reload();
    this.candidates.reload();
  });

  /** The collar of the last attempt, to recognise it if the answer was lost. */
  private readonly intended = signal<number | null>(null);
  protected readonly appearsSaved = computed(
    () =>
      this.command.failure()?.kind === 'unknown' &&
      !this.record.isLoading() &&
      this.animal()?.collar?.id === this.intended(),
  );

  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => recordKey(params.get('id'))),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.command.reset();
        this.candidates.reset();
        this.review.set(null);
      });
  }

  protected startReview(): void {
    const animal = this.animal();
    const collar = this.candidates.selected();
    if (!animal || !collar || this.command.failure() || this.record.isLoading()) {
      return;
    }
    const worn = animal.collar;
    this.review.set({
      animalId: animal.id,
      current: worn && {
        assignmentId: worn.assignmentId,
        identifier: worn.identifier,
        label: worn.label,
      },
      collar,
    });
    this.afterRender(() => this.reviewHeading()?.nativeElement.focus());
  }

  protected back(): void {
    if (!this.command.submitting()) {
      this.review.set(null);
      this.afterRender(() => {
        (this.reviewButton()?.nativeElement as HTMLElement | undefined)?.focus();
      });
    }
  }

  protected confirm(): void {
    const review = this.review();
    if (!review) {
      return;
    }
    const { animalId, current, collar } = review;
    const pair = { livestockId: animalId, deviceId: collar.id };
    this.intended.set(collar.id);
    this.command.run(
      this.api
        .assign(
          current
            ? { ...pair, replaceExisting: true, expectedAssignmentId: current.assignmentId }
            : { ...pair, replaceExisting: false },
        )
        .pipe(
          switchMap(() =>
            from(
              this.router.navigate(['/livestock', animalId], {
                queryParams: this.listParams(),
                replaceUrl: true,
                info: { saved: current ? 'collar-replaced' : 'collar-assigned' } satisfies Saved,
              }),
            ),
          ),
        ),
    );
  }

  protected cancel(): void {
    if (!this.command.submitting()) {
      void this.router.navigate(this.detailLink(), {
        queryParams: this.listParams(),
        replaceUrl: true,
        info: { focus: 'assignment' } satisfies ReturnFocus,
      });
    }
  }

  protected reviewAgain(): void {
    this.command.dismiss();
    this.afterRender(() => {
      this.content().nativeElement.focus();
    });
  }

  protected retry(): void {
    this.record.reload();
    this.capabilities.reload();
  }

  private afterRender(action: () => void): void {
    afterNextRender(action, { injector: this.injector });
  }
}
