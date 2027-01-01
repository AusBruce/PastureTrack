import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ConfigApi } from '../../api/config-api';
import { LivestockApi } from '../../api/livestock-api';
import { MapApi } from '../../api/map-api';
import { MovementHistory, MovementPoint, MovementsApi } from '../../api/movements-api';
import { FarmTimePipe } from '../../shared/farm-time';
import { failureOf, recordKey } from '../../shared/load-failure';
import { MapArea, MapCanvas, MapTrack } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { PICKER_PAGE_SIZE, pickerState, RecordPicker } from '../../shared/record-picker';

const MAX_RANGE_DAYS = 31;
export const READINGS_PAGE_SIZE = 20;

/** One stretch without a gap or a collar change, and what came before it. */
interface Segment {
  readonly points: readonly MovementPoint[];
  readonly start: MovementPoint;
  readonly end: MovementPoint;
  readonly after: 'Gap' | 'CollarChange' | null;
}

/** The first that is not blank, or an empty field. */
const firstOf = (...values: (string | undefined)[]): string =>
  values.find((value) => value !== undefined && value !== '') ?? '';

/** An instant in the address is not something a date field can show. */
const clockText = (value: string | undefined): string =>
  value?.endsWith('Z') ? '' : (value ?? '');

/** Both ends are farm-clock text, so they are compared as clock readings, not as instants. */
function checkRange(group: AbstractControl): ValidationErrors | null {
  const { from, to } = group.value as { from: string; to: string };
  if (!from || !to) {
    return null;
  }
  const days = (Date.parse(`${to}Z`) - Date.parse(`${from}Z`)) / 86_400_000;
  if (days < 0) {
    return { backwards: true };
  }
  return days > MAX_RANGE_DAYS ? { tooLong: true } : null;
}

/** Where one animal has been (FR-015). The address holds the animal and the range. */
@Component({
  selector: 'app-livestock-movements-page',
  imports: [
    FarmTimePipe,
    MapCanvas,
    MatButtonModule,
    MatPaginatorModule,
    PageHeader,
    ReactiveFormsModule,
    RecordPicker,
    RouterLink,
  ],
  templateUrl: './livestock-movements-page.html',
  styleUrl: './livestock-movements-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockMovementsPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });

  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly fromMap = computed(() => this.queryParams().get('via') === 'map');
  private readonly asked = computed(
    () => {
      const id = this.id();
      const query = this.queryParams();
      return id === null
        ? undefined
        : {
            id,
            from: query.get('from') ?? '',
            to: query.get('to') ?? '',
            page: recordKey(query.get('page')) ?? 1,
          };
    },
    // Only a different question is asked again.
    { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
  );

  private readonly resource = inject(MovementsApi).resource(this.asked);
  protected readonly history = computed<MovementHistory | undefined>(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );
  protected readonly loading = this.resource.isLoading;
  /** What went wrong, if anything did. A refused range is the reader's to correct. */
  protected readonly failure = computed(() => {
    if (this.id() === null) {
      return 'not-found';
    }
    if (this.resource.status() !== 'error') {
      return null;
    }
    const status = this.resource.statusCode();
    return status === 400 ? 'invalid' : failureOf(status);
  });

  private readonly config = inject(ConfigApi).resource();
  protected readonly tiles = computed(() =>
    this.config.hasValue() ? this.config.value().tiles : null,
  );
  private readonly paddocks = inject(MapApi).paddocksResource();
  protected readonly areas = computed<readonly MapArea[]>(() =>
    this.paddocks.hasValue()
      ? this.paddocks.value().map((p) => ({ id: p.id, name: p.name, vertices: p.boundary ?? [] }))
      : [],
  );

  protected readonly segments = computed<readonly Segment[]>(() => {
    const stretches: MovementPoint[][] = [];
    for (const point of this.history()?.points ?? []) {
      if (point.break !== null || stretches.length === 0) {
        stretches.push([]);
      }
      stretches[stretches.length - 1].push(point);
    }
    return stretches.map((points) => ({
      points,
      start: points[0],
      end: points[points.length - 1],
      after: points[0].break,
    }));
  });
  protected readonly tracks = computed<readonly MapTrack[]>(() => this.segments());

  /** The server page: which readings of the range these are. */
  protected readonly pageSpan = computed(() => {
    const history = this.history();
    if (!history || history.totalCount <= history.pageSize) {
      return null;
    }
    const first = (history.page - 1) * history.pageSize + 1;
    return {
      first,
      last: first + history.points.length - 1,
      total: history.totalCount,
      pages: Math.ceil(history.totalCount / history.pageSize),
    };
  });

  /** The page of the readings table. */
  protected readonly tablePage = signal(0);
  protected readonly readingsPageSize = READINGS_PAGE_SIZE;
  protected readonly readings = computed(() => {
    const start = this.tablePage() * READINGS_PAGE_SIZE;
    return (this.history()?.points ?? []).slice(start, start + READINGS_PAGE_SIZE);
  });

  protected readonly form = new FormGroup(
    {
      from: new FormControl('', { nonNullable: true }),
      to: new FormControl('', { nonNullable: true }),
    },
    { validators: checkRange },
  );

  private readonly livestock = inject(LivestockApi);
  protected readonly choosing = signal(false);
  protected readonly picker = pickerState(
    (search, page) =>
      this.livestock
        .list({
          search,
          paddockId: null,
          type: '',
          collarStatus: '',
          alertState: '',
          sort: 'identifier',
          page,
          pageSize: PICKER_PAGE_SIZE,
        })
        .pipe(
          map((list) => ({
            totalCount: list.totalCount,
            items: list.items.map((animal) => ({
              id: animal.id,
              title: animal.identifier,
              details: [animal.name ?? 'Name unavailable', animal.type],
            })),
          })),
        ),
    () => this.choosing(),
  );

  protected readonly announcement = computed(() => {
    if (this.loading()) {
      return 'Loading movement history.';
    }
    const history = this.history();
    if (!history) {
      return '';
    }
    return history.totalCount
      ? `${history.totalCount.toString()} readings in ${this.segments().length.toString()} stretches.`
      : 'No readings were recorded in this range.';
  });

  constructor() {
    // The fields show the range asked for, or the one the server chose. Typing is not overwritten.
    effect(() => {
      const history = this.history();
      const asked = this.asked();
      untracked(() => {
        this.tablePage.set(0);
        if (!this.form.dirty) {
          this.form.setValue({
            from: firstOf(clockText(asked?.from), history?.fromLocal),
            to: firstOf(clockText(asked?.to), history?.toLocal),
          });
        }
      });
    });
  }

  protected show(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      return;
    }
    const { from, to } = this.form.getRawValue();
    this.form.markAsPristine();
    const asked = this.asked();
    if (asked?.from === from && asked.to === to && asked.page === 1) {
      this.resource.reload();
      return;
    }
    void this.navigate({ from: from || null, to: to || null, page: null });
  }

  protected lastDay(): void {
    this.form.reset();
    const asked = this.asked();
    if (asked && !asked.from && !asked.to && asked.page === 1) {
      this.resource.reload();
      return;
    }
    void this.navigate({ from: null, to: null, page: null });
  }

  protected turn(step: -1 | 1): void {
    const history = this.history();
    const span = this.pageSpan();
    const asked = this.asked();
    if (!history || !span || !asked || this.loading()) {
      return;
    }
    const page = history.page + step;
    if (page >= 1 && page <= span.pages) {
      // A typed range means the same again as it stands. The default "last day" moves, so it is
      // pinned to the exact instants the server resolved.
      const typed = asked.from !== '' || asked.to !== '';
      void this.navigate(typed ? { page } : { from: history.from, to: history.to, page });
    }
  }

  protected retry(): void {
    this.resource.reload();
  }

  protected pageReadings(event: PageEvent): void {
    this.tablePage.set(event.pageIndex);
  }

  protected choose(id: number): void {
    this.choosing.set(false);
    this.picker.reset();
    void this.router.navigate(['/livestock', id, 'movements'], {
      queryParams: { page: null },
      queryParamsHandling: 'merge',
    });
  }

  private navigate(queryParams: Record<string, string | number | null>): Promise<boolean> {
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams,
      queryParamsHandling: 'merge',
    });
  }
}
