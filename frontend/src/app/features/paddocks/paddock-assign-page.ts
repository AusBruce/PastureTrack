import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  linkedSignal,
  ResourceStatus,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import {
  catchError,
  distinctUntilChanged,
  EMPTY,
  exhaustMap,
  filter,
  finalize,
  from,
  map,
  merge,
  mergeMap,
  Observable,
  of,
  skip,
  Subject,
  switchMap,
  takeUntil,
  tap,
  timer,
  toArray,
} from 'rxjs';
import { canManagePaddocks, CapabilitiesApi } from '../../api/capabilities-api';
import { LivestockApi } from '../../api/livestock-api';
import { PaddockAssignmentsApi } from '../../api/paddock-assignments-api';
import { PaddocksApi } from '../../api/paddocks-api';
import { ConfirmData, ConfirmDialog } from '../../shared/confirm-dialog';
import { recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import {
  Chosen,
  fromDetail,
  fromListItem,
  MAX_SELECTED,
  MoveFailure,
  moveFailureOf,
} from './selection';

export const ASSIGN_PAGE_SIZE = 25;
export const ASSIGN_DEBOUNCE_MS = 300;
/** Records are read again a few at a time. */
const READS_AT_ONCE = 6;
/** This page's own parameters. Any others belong to where the visit began and are carried back. */
const OWN_PARAMS = ['to', 'current', 'find', 'pg', 'animal'];

/** What the user confirmed, fixed when they did. */
interface Move {
  readonly kind: 'assign' | 'remove';
  readonly paddock: { readonly id: number; readonly name: string } | null;
  readonly animals: readonly Chosen[];
}

const plural = (count: number): string =>
  `${count.toString()} ${count === 1 ? 'animal' : 'animals'}`;

const REASONS = {
  NotFound: 'no longer exists',
  Archived: 'has been archived',
  Changed: 'was moved by someone else',
  Ended: 'is no longer in that paddock',
} as const;

/**
 * Puts one or more animals in a paddock, or takes them out (AC-009.1, AC-009.2, AC-009.4). Animals
 * stay chosen across searches and pages, and all of them are listed, so that nothing unseen is sent.
 *
 * The selection holds what the user was shown when choosing, and only a read of the animal itself
 * replaces it. A page of the list never does: it may be older. The server refuses a move from what
 * is no longer so.
 */
@Component({
  selector: 'app-paddock-assign-page',
  imports: [
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatPaginatorModule,
    MatSelectModule,
    PageHeader,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './paddock-assign-page.html',
  styleUrls: ['./paddock-page.scss', './paddock-assign-page.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaddockAssignPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly livestock = inject(LivestockApi);
  private readonly assignments = inject(PaddockAssignmentsApi);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly panel = viewChild<ElementRef<HTMLElement>>('outcomePanel');

  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly target = computed(() => recordKey(this.params().get('to')));
  protected readonly current = computed(() => recordKey(this.params().get('current')));
  protected readonly find = computed(() => (this.params().get('find') ?? '').trim());
  protected readonly page = computed(() => recordKey(this.params().get('pg')) ?? 1);
  protected readonly animalId = computed(() => recordKey(this.params().get('animal')));
  protected readonly backParams = computed<Params>(() => {
    const params = this.params();
    return Object.fromEntries(
      params.keys.filter((key) => !OWN_PARAMS.includes(key)).map((key) => [key, params.get(key)]),
    );
  });

  protected readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = computed(() => {
    if (this.capabilities.hasValue()) {
      return canManagePaddocks(this.capabilities) ? 'form' : 'unavailable';
    }
    return this.capabilities.status() === 'error' ? 'error' : 'loading';
  });

  protected readonly paddocks = inject(PaddocksApi).optionsResource();
  protected readonly options = computed(() =>
    this.paddocks.hasValue() ? this.paddocks.value() : [],
  );
  protected readonly destination = computed(() =>
    this.options().find((paddock) => paddock.id === this.target()),
  );

  private readonly results = rxResource({
    params: () => ({ search: this.find(), paddockId: this.current(), page: this.page() }),
    stream: ({ params }) =>
      this.livestock.list({
        ...params,
        type: '',
        collarStatus: '',
        alertState: '',
        sort: 'identifier',
        pageSize: ASSIGN_PAGE_SIZE,
      }),
  });
  protected readonly items = computed(() =>
    this.results.hasValue() ? this.results.value().items.map(fromListItem) : [],
  );
  /** Kept while another page loads, so that the pager, and the focus on it, stay. */
  protected readonly total = linkedSignal<ResourceStatus, number>({
    source: this.results.status,
    computation: (status, previous) => {
      if (this.results.hasValue()) {
        return this.results.value().totalCount;
      }
      return status === 'error' ? 0 : (previous?.value ?? 0);
    },
  });
  protected readonly searching = this.results.isLoading;
  /** The rows on screen are being read again, and may still say where an animal was. */
  protected readonly refreshing = computed(() => this.results.status() === 'reloading');
  protected readonly searchFailed = computed(() => this.results.status() === 'error');
  protected readonly pageSize = ASSIGN_PAGE_SIZE;

  protected readonly searchBox = new FormControl('', { nonNullable: true });

  private readonly chosen = signal<ReadonlyMap<number, Chosen>>(new Map());
  protected readonly selected = computed(() =>
    [...this.chosen().values()].sort((a, b) => a.identifier.localeCompare(b.identifier)),
  );
  protected readonly pageChosen = computed(
    () => this.items().filter((item) => this.chosen().has(item.id)).length,
  );
  /** Chosen animals that an assignment would move, and those that are in the destination already. */
  protected readonly moving = computed(() =>
    this.destination()
      ? this.selected().filter((animal) => animal.paddockId !== this.target())
      : [],
  );
  protected readonly summary = computed(() => {
    const selected = this.selected();
    const destination = this.destination();
    const none = selected.filter((animal) => animal.paddockId === null).length;
    if (!destination) {
      return `${plural(selected.length - none)} in a paddock, ${plural(none)} in none.`;
    }
    const here = selected.filter((animal) => animal.paddockId === destination.id).length;
    const elsewhere = selected.length - none - here;
    return `${elsewhere.toString()} will move from another paddock, ${none.toString()} will be given one, ${here.toString()} already there.`;
  });
  protected readonly removable = computed(() =>
    this.selected().filter((animal) => animal.assignmentId !== null),
  );
  protected readonly tooMany = computed(() => this.selected().length > MAX_SELECTED);
  protected readonly maxSelected = MAX_SELECTED;

  protected readonly submitting = signal(false);
  protected readonly done = signal('');
  protected readonly failure = signal<MoveFailure | null>(null);
  protected readonly refused = signal<readonly string[]>([]);

  protected readonly announcement = computed(() => {
    if (this.submitting()) {
      return 'Saving the change.';
    }
    if (this.searching()) {
      return 'Searching…';
    }
    if (this.searchFailed()) {
      return '';
    }
    return `${plural(this.total())} found. ${plural(this.selected().length)} selected.`;
  });

  private readonly moves = new Subject<Move>();
  /** Animals the user has just chosen or let go. A read still out for one must not undo that. */
  private readonly decided = new Subject<readonly number[] | 'all'>();

  constructor() {
    this.route.queryParamMap
      .pipe(
        map((params) => (params.get('find') ?? '').trim()),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe((find) => {
        // Left alone if it already says this, so that typing a space is not undone.
        if (this.searchBox.value.trim() !== find) {
          this.searchBox.setValue(find, { emitEvent: false });
        }
      });
    const searchAddressed = this.route.queryParamMap.pipe(
      map((params) => (params.get('find') ?? '').trim()),
      distinctUntilChanged(),
      skip(1),
    );
    this.searchBox.valueChanges
      .pipe(
        // Debounced typing. Going Back abandons what has not been applied yet.
        switchMap((value) =>
          timer(ASSIGN_DEBOUNCE_MS).pipe(
            map(() => value.trim()),
            takeUntil(searchAddressed),
          ),
        ),
        filter((value) => value !== this.find()),
        takeUntilDestroyed(),
      )
      .subscribe((find) => {
        this.show({ find: find || null, pg: null }, true);
      });

    // The animal the visit came from is chosen to begin with. A move, or the user's own choice about
    // that animal, ends the read, so that a late answer cannot undo either.
    this.route.queryParamMap
      .pipe(
        map((params) => recordKey(params.get('animal'))),
        distinctUntilChanged(),
        switchMap((id) =>
          id === null
            ? EMPTY
            : this.reread([id]).pipe(
                takeUntil(
                  merge(
                    this.moves,
                    this.decided.pipe(filter((ids) => ids === 'all' || ids.includes(id))),
                  ),
                ),
              ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe();

    // A page past the end, after animals have moved out of the filter, goes to the last one.
    effect(() => {
      if (this.results.hasValue() && !this.items().length && this.total() > 0) {
        untracked(() => {
          this.show({ pg: Math.ceil(this.total() / ASSIGN_PAGE_SIZE) }, true);
        });
      }
    });

    this.moves
      .pipe(
        // One at a time, and never sent again without the user confirming.
        exhaustMap((move) => {
          this.submitting.set(true);
          this.done.set('');
          this.failure.set(null);
          return this.send(move).pipe(
            finalize(() => {
              this.submitting.set(false);
              this.focusOutcome();
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected chooseTarget(id: number): void {
    this.show({ to: id }, true);
  }

  protected filterBy(id: number | null): void {
    this.show({ current: id, pg: null }, false);
  }

  protected turnPage({ pageIndex }: PageEvent): void {
    this.show({ pg: pageIndex === 0 ? null : pageIndex + 1 }, false);
  }

  protected retrySearch(): void {
    this.results.reload();
  }

  protected isChosen(id: number): boolean {
    return this.chosen().has(id);
  }

  protected toggle(animal: Chosen): void {
    if (!this.submitting() && !this.refreshing()) {
      this.decided.next([animal.id]);
      this.update((chosen) => {
        if (!chosen.delete(animal.id)) {
          chosen.set(animal.id, animal);
        }
      });
    }
  }

  /** Only the animals on screen. */
  protected togglePage(): void {
    if (this.submitting() || this.refreshing()) {
      return;
    }
    const all = this.pageChosen() === this.items().length;
    this.decided.next(this.items().map((item) => item.id));
    this.update((chosen) => {
      for (const item of this.items()) {
        if (all) {
          chosen.delete(item.id);
        } else {
          chosen.set(item.id, item);
        }
      }
    });
  }

  protected drop(id: number): void {
    if (!this.submitting()) {
      this.decided.next([id]);
      this.update((chosen) => chosen.delete(id));
    }
  }

  protected clear(): void {
    if (!this.submitting()) {
      this.decided.next('all');
      this.chosen.set(new Map());
    }
  }

  protected confirm(kind: 'assign' | 'remove'): void {
    const animals = kind === 'assign' ? this.moving() : this.removable();
    // Those shown as already there are sent too: if one has since left, the server says so.
    const sent = kind === 'assign' ? this.selected() : animals;
    const paddock = kind === 'assign' ? (this.destination() ?? null) : null;
    if (
      this.submitting() ||
      this.tooMany() ||
      !animals.length ||
      (kind === 'assign' && !paddock) ||
      this.dialog.openDialogs.length
    ) {
      return;
    }
    const elsewhere = animals.filter((animal) => animal.paddockId !== null).length;
    const data: ConfirmData = paddock
      ? {
          title: `Assign ${plural(animals.length)} to ${paddock.name}?`,
          lines: [
            elsewhere
              ? `${plural(elsewhere)} will leave another paddock. The earlier assignment is kept in history.`
              : 'None of them is in a paddock now.',
            'Their recorded positions do not change.',
          ],
          confirm: 'Assign',
        }
      : {
          title: `Remove ${plural(animals.length)} from their paddocks?`,
          lines: ['Each will have no paddock. The assignments are kept in history.'],
          confirm: 'Remove',
        };
    this.dialog
      .open<ConfirmDialog, ConfirmData, boolean>(ConfirmDialog, { data })
      .afterClosed()
      .pipe(filter((confirmed) => confirmed === true))
      .subscribe(() => {
        this.moves.next({ kind, paddock, animals: sent });
      });
  }

  private send({ paddock, animals }: Move): Observable<unknown> {
    const request$: Observable<string> = paddock
      ? this.assignments
          .assign({
            paddockId: paddock.id,
            animals: animals.map((animal) => ({
              livestockId: animal.id,
              expectedAssignmentId: animal.assignmentId,
            })),
          })
          .pipe(
            map(({ assigned, unchanged }) => {
              const there = unchanged.length ? ` ${plural(unchanged.length)} already there.` : '';
              return `${plural(assigned.length)} assigned to ${paddock.name}.${there}`;
            }),
          )
      : this.assignments
          .end(animals.flatMap((animal) => animal.assignmentId ?? []))
          .pipe(map(({ ended }) => `${plural(ended.length)} removed from their paddocks.`));

    return request$.pipe(
      tap((message) => {
        this.done.set(message);
        this.chosen.set(new Map());
        this.refresh();
      }),
      catchError((error: unknown) => {
        const failure = moveFailureOf(error);
        this.failure.set(failure);
        this.refresh();
        if (failure.kind === 'refused') {
          this.refused.set(
            failure.refusals.map((refusal) => {
              const animal = animals.find((a) => a.id === refusal.livestockId);
              return `${animal?.identifier ?? 'An assignment'} ${REASONS[refusal.reason]}.`;
            }),
          );
          // Read again, so that the next confirmation is of where they are now.
          const ids = failure.refusals.map((refusal) => refusal.livestockId);
          return this.reread(ids.filter((id) => id !== null));
        }
        return failure.kind === 'unknown' ? this.reread(animals.map((animal) => animal.id)) : EMPTY;
      }),
    );
  }

  /**
   * Reads these animals again and chooses them as they are now. One that is archived or gone is
   * dropped; one that cannot be read is left as it was, and the server checks it again.
   */
  private reread(ids: readonly number[]): Observable<unknown> {
    return from(ids).pipe(
      mergeMap(
        (id) =>
          this.livestock.detail(id).pipe(
            map((animal) => ({ id, now: animal.archivedAt ? null : fromDetail(animal) })),
            catchError((error: unknown) =>
              (error as { status?: number }).status === 404 ? of({ id, now: null }) : EMPTY,
            ),
          ),
        READS_AT_ONCE,
      ),
      toArray(),
      tap((read) => {
        this.update((chosen) => {
          for (const { id, now } of read) {
            if (now) {
              chosen.set(id, now);
            } else {
              chosen.delete(id);
            }
          }
        });
      }),
    );
  }

  private refresh(): void {
    this.results.reload();
    this.paddocks.reload();
  }

  private update(change: (chosen: Map<number, Chosen>) => unknown): void {
    const next = new Map(this.chosen());
    change(next);
    const held = this.chosen();
    if (next.size !== held.size || [...next].some(([id, animal]) => held.get(id) !== animal)) {
      this.chosen.set(next);
    }
  }

  private show(changes: Params, replaceUrl: boolean): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: changes,
      queryParamsHandling: 'merge',
      replaceUrl,
    });
  }

  private focusOutcome(): void {
    afterNextRender(() => this.panel()?.nativeElement.focus(), { injector: this.injector });
  }
}
