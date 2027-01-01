import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { DecimalPipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, exhaustMap, filter, finalize, from, Subject, switchMap } from 'rxjs';
import { canManagePaddocks, CapabilitiesApi } from '../../api/capabilities-api';
import { ConfigApi } from '../../api/config-api';
import { Paddock, PaddocksApi } from '../../api/paddocks-api';
import { ConfirmData, ConfirmDialog } from '../../shared/confirm-dialog';
import { failureOf, recordKey } from '../../shared/load-failure';
import { MapArea, MapCanvas } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { PaddockFailure, paddockFailureOf } from './paddock-failure';
import { PaddockNotice } from './paddock-notice';

/** One paddock: its boundary, who is assigned to it, and retiring it (AC-008.4, AC-008.5). */
@Component({
  selector: 'app-paddock-detail-page',
  imports: [DecimalPipe, MapCanvas, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './paddock-detail-page.html',
  styleUrl: './paddock-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaddockDetailPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(PaddocksApi);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly panel = viewChild<ElementRef<HTMLElement>>('problemPanel');

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));

  private readonly capabilities = inject(CapabilitiesApi).resource();
  private readonly config = inject(ConfigApi).resource();
  protected readonly tiles = computed(() =>
    this.config.hasValue() ? this.config.value().tiles : null,
  );

  protected readonly resource = this.api.detailResource(this.id);
  protected readonly paddock = computed(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );
  protected readonly writable = computed(
    () => canManagePaddocks(this.capabilities) && this.paddock()?.retiredAt === null,
  );
  protected readonly areas = computed<readonly MapArea[]>(() => {
    const paddock = this.paddock();
    return paddock
      ? [{ id: paddock.id, name: paddock.name, vertices: paddock.boundary ?? [] }]
      : [];
  });

  protected readonly view = computed(() => {
    if (this.paddock()) {
      return 'paddock';
    }
    if (this.id() === null) {
      return 'not-found';
    }
    if (this.resource.status() === 'error') {
      return failureOf(this.resource.statusCode()) === 'not-found' ? 'not-found' : 'error';
    }
    return 'loading';
  });

  protected readonly heading = computed(
    () =>
      this.paddock()?.name ??
      (this.view() === 'not-found' ? 'Paddock not found' : 'Paddock detail'),
  );

  protected readonly notice =
    (inject(Router).currentNavigation()?.extras.info as Partial<PaddockNotice> | undefined)
      ?.notice ?? '';

  protected readonly retiring = signal(false);
  /** Why the last attempt to retire did not, until another paddock is shown. */
  protected readonly problem = linkedSignal<number | null, PaddockFailure | null>({
    source: this.id,
    computation: () => null,
  });

  protected readonly announcement = computed(() => {
    if (this.retiring()) {
      return 'Retiring the paddock.';
    }
    if (this.resource.isLoading()) {
      return 'Loading the paddock.';
    }
    return this.view() === 'paddock' ? `${this.notice} Paddock loaded.`.trim() : '';
  });

  private readonly retirements = new Subject<Paddock>();

  constructor() {
    this.retirements
      .pipe(
        // One at a time: a second request while one is out is not sent.
        exhaustMap((paddock) => {
          this.retiring.set(true);
          this.problem.set(null);
          return this.api.retire(paddock.id, paddock.version).pipe(
            switchMap(() =>
              from(
                this.router.navigate(['/paddocks'], {
                  info: { notice: `${paddock.name} was retired.` } satisfies PaddockNotice,
                }),
              ),
            ),
            catchError((error: unknown) => {
              this.problem.set(paddockFailureOf(error));
              // What is on screen is out of date, or may be.
              this.resource.reload();
              this.focusPanel();
              return EMPTY;
            }),
            finalize(() => {
              this.retiring.set(false);
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  /** What is shown now is what is confirmed, and its version is what is sent. */
  protected retire(): void {
    const paddock = this.paddock();
    if (
      !paddock ||
      this.retiring() ||
      this.resource.isLoading() ||
      this.dialog.openDialogs.length
    ) {
      return;
    }
    if (paddock.assignedAnimals > 0) {
      this.problem.set({ kind: 'occupied', assignedAnimals: paddock.assignedAnimals });
      // Someone may have moved them since the page was read.
      this.resource.reload();
      this.focusPanel();
      return;
    }
    const data: ConfirmData = {
      title: `Retire ${paddock.name}?`,
      lines: [
        'It leaves the paddock lists and the farm map, and no animal can be assigned to it.',
        'Its history is kept and its name stays reserved. A retired paddock cannot be restored.',
      ],
      confirm: 'Retire paddock',
    };
    this.dialog
      .open<ConfirmDialog, ConfirmData, boolean>(ConfirmDialog, { data })
      .afterClosed()
      .pipe(filter((confirmed) => confirmed === true))
      .subscribe(() => {
        this.retirements.next(paddock);
      });
  }

  private focusPanel(): void {
    afterNextRender(
      () => {
        this.panel()?.nativeElement.focus();
      },
      { injector: this.injector },
    );
  }
}
