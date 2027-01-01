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
import { DevicesApi } from '../../api/devices-api';
import { LivestockApi, LivestockListItem } from '../../api/livestock-api';
import { assignmentCommand, pageState, ReturnFocus } from '../../shared/assignment-command';
import { AssignmentProblem } from '../../shared/assignment-problem';
import { recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import {
  PICKER_PAGE_SIZE,
  PickerItem,
  pickerState,
  RecordPicker,
} from '../../shared/record-picker';
import type { Saved } from './device-form';
import { parseQuery, toParams } from './device-query';

interface AnimalChoice extends PickerItem {
  readonly identifier: string;
  readonly name: string | null;
}

/** What the user is asked to confirm. The command is built from this and nothing newer. */
interface Review {
  readonly deviceId: number;
  readonly animal: AnimalChoice;
}

const toChoice = (animal: LivestockListItem): AnimalChoice => ({
  id: animal.id,
  identifier: animal.identifier,
  name: animal.name,
  title: animal.identifier,
  details: [animal.name ?? 'Name unavailable', animal.type, animal.paddockName ?? 'No paddock'],
});

/**
 * Puts one collar on an animal that has none. Moving a worn collar means removing it first, and
 * replacing an animal's collar starts from the animal.
 */
@Component({
  selector: 'app-device-assign-page',
  imports: [AssignmentProblem, MatButtonModule, PageHeader, RecordPicker, RouterLink],
  templateUrl: './device-assign-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceAssignPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(AssignmentsApi);
  private readonly livestock = inject(LivestockApi);
  private readonly injector = inject(Injector);
  private readonly content = viewChild.required<ElementRef<HTMLElement>>('content');
  private readonly reviewHeading = viewChild<ElementRef<HTMLElement>>('reviewHeading');
  private readonly reviewButton = viewChild('reviewButton', { read: ElementRef<HTMLElement> });

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));
  protected readonly detailLink = computed(() => {
    const id = this.id();
    return id === null ? ['/devices'] : ['/devices', id];
  });

  protected readonly record = inject(DevicesApi).detailResource(this.id);
  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = pageState(this.id, this.record, this.capabilities, () =>
    canManageAssignments(this.capabilities),
  );
  protected readonly device = computed(() =>
    this.record.hasValue() ? this.record.value() : undefined,
  );

  protected readonly candidates = pickerState(
    (search, page) =>
      this.livestock
        .list({
          search,
          paddockId: null,
          type: '',
          collarStatus: 'Unassigned',
          alertState: '',
          sort: 'identifier',
          page,
          pageSize: PICKER_PAGE_SIZE,
        })
        .pipe(map((list) => ({ items: list.items.map(toChoice), totalCount: list.totalCount }))),
    () => this.view() === 'ready' && this.device()?.livestock === null,
  );

  protected readonly review = signal<Review | null>(null);
  protected readonly command = assignmentCommand(() => {
    this.review.set(null);
    this.record.reload();
    this.candidates.reload();
  });

  /** The animal of the last attempt, to recognise it if the answer was lost. */
  private readonly intended = signal<number | null>(null);
  protected readonly appearsSaved = computed(
    () =>
      this.command.failure()?.kind === 'unknown' &&
      !this.record.isLoading() &&
      this.device()?.livestock?.id === this.intended(),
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
    const device = this.device();
    const animal = this.candidates.selected();
    if (!device || !animal || this.command.failure() || this.record.isLoading()) {
      return;
    }
    this.review.set({ deviceId: device.id, animal });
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
    const { deviceId, animal } = review;
    this.intended.set(animal.id);
    this.command.run(
      this.api.assign({ livestockId: animal.id, deviceId, replaceExisting: false }).pipe(
        switchMap(() =>
          from(
            this.router.navigate(['/devices', deviceId], {
              queryParams: this.listParams(),
              replaceUrl: true,
              info: { saved: 'collar-assigned' } satisfies Saved,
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
