import { DOCUMENT } from '@angular/common';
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
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  catchError,
  distinctUntilChanged,
  exhaustMap,
  filter,
  fromEvent,
  map,
  merge,
  of,
  Subject,
  switchMap,
  tap,
  timer,
} from 'rxjs';
import { ConfigApi } from '../../api/config-api';
import { MapApi, MapPosition, MapPositions } from '../../api/map-api';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { FarmTimePipe } from '../../shared/farm-time';
import { recordKey } from '../../shared/load-failure';
import { LocationShape } from '../../shared/map/location-shape';
import { MapCanvas, MapPoint, MapView } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { AnimalList } from './animal-list';
import { MapViewMemory } from './map-view-memory';

/** Used only if the server's settings cannot be read. */
const FALLBACK_REFRESH_SECONDS = 10;

/**
 * The farm map (FR-003). Positions are read again while the page is open and visible, one request at
 * a time. The address holds what is selected, so that it survives going to an animal and back.
 */
@Component({
  selector: 'app-map-page',
  imports: [
    AnimalList,
    CollarStatusBadge,
    FarmTimePipe,
    LocationShape,
    MapCanvas,
    MatButtonModule,
    PageHeader,
    RouterLink,
  ],
  templateUrl: './map-page.html',
  styleUrl: './map-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MapPage {
  private readonly api = inject(MapApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  protected readonly memory = inject(MapViewMemory);

  private readonly canvas = viewChild(MapCanvas);
  private readonly list = viewChild(AnimalList);
  private readonly panelHeading = viewChild<ElementRef<HTMLElement>>('panelHeading');
  private readonly mapRegion = viewChild<ElementRef<HTMLElement>>('mapRegion');

  private readonly config = inject(ConfigApi).resource();
  protected readonly tiles = computed(() =>
    this.config.hasValue() ? this.config.value().tiles : null,
  );
  protected readonly tilesFailed = signal(false);

  /** The last answer, kept while newer ones are asked for and after one fails. */
  protected readonly positions = signal<MapPositions | undefined>(undefined);
  protected readonly failed = signal(false);
  protected readonly requesting = signal(false);
  /** Set while a refresh the user asked for is out, so that polling stays quiet. */
  protected readonly refreshing = signal(false);
  private readonly refreshRequests = new Subject<void>();

  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly selectedId = computed(() => recordKey(this.queryParams().get('animal')));
  protected readonly selected = computed<MapPosition | undefined>(() =>
    this.positions()?.items.find((animal) => animal.id === this.selectedId()),
  );

  protected readonly showAnimals = signal(this.memory.showAnimals);
  protected readonly initialView = this.memory.view;

  protected readonly points = computed<readonly MapPoint[]>(() =>
    (this.positions()?.items ?? []).map((animal) => ({
      id: animal.id,
      latitude: animal.latitude,
      longitude: animal.longitude,
      stale: animal.isStale,
      title: `${animal.identifier}, ${animal.isStale ? 'stale location' : 'current location'}`,
    })),
  );

  protected readonly staleCount = computed(
    () => this.positions()?.items.filter((animal) => animal.isStale).length ?? 0,
  );

  protected readonly announcement = computed(() => {
    if (!this.positions()) {
      return this.failed() ? 'The farm map could not be loaded.' : 'Loading the farm map.';
    }
    if (this.failed()) {
      return 'Positions could not be refreshed. Those shown may be out of date.';
    }
    const selected = this.selectedId();
    const animal = this.selected();
    if (animal) {
      return `Selected ${animal.identifier}, ${animal.isStale ? 'stale' : 'current'} location.`;
    }
    return selected === null ? 'Farm map loaded.' : 'The selected animal is not on the map.';
  });

  constructor() {
    const seconds = computed(() => {
      if (this.config.hasValue()) {
        return this.config.value().refreshSeconds;
      }
      return this.config.status() === 'error' ? FALLBACK_REFRESH_SECONDS : null;
    });
    const visible = () => this.document.visibilityState !== 'hidden';
    const polls = toObservable(seconds).pipe(
      filter((value): value is number => value !== null),
      distinctUntilChanged(),
      switchMap((value) =>
        merge(
          timer(0, value * 1000),
          // Coming back to the tab does not wait for the next tick.
          fromEvent(this.document, 'visibilitychange'),
        ),
      ),
      filter(visible),
    );

    merge(polls, this.refreshRequests)
      .pipe(
        // A request still out is left to finish; nothing is queued behind it.
        exhaustMap(() => {
          this.requesting.set(true);
          return this.api.positions().pipe(
            tap((positions) => {
              this.positions.set(positions);
              this.failed.set(false);
            }),
            catchError(() => {
              this.failed.set(true);
              return of(null);
            }),
            map(() => null),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.requesting.set(false);
        this.refreshing.set(false);
      });
  }

  protected refresh(): void {
    if (this.requesting()) {
      return;
    }
    if (!this.config.hasValue()) {
      this.config.reload();
    }
    this.refreshing.set(true);
    this.refreshRequests.next();
  }

  protected resetView(): void {
    this.canvas()?.fit();
  }

  protected toggleAnimals(): void {
    this.showAnimals.update((show) => !show);
    this.memory.showAnimals = this.showAnimals();
  }

  protected rememberView(view: MapView): void {
    this.memory.view = view;
  }

  /** From the list or the keyboard, focus follows to the details. */
  protected selectFromList(id: number): void {
    this.select(id, () => this.panelHeading()?.nativeElement.focus());
  }

  /** From a marker, the pointer stays where it is; on a narrow screen the details come into view. */
  protected selectFromMap(id: number): void {
    this.select(id, () => {
      const heading = this.panelHeading()?.nativeElement;
      // Not every environment that runs this can scroll.
      if (heading && 'scrollIntoView' in heading) {
        heading.scrollIntoView({ block: 'nearest' });
      }
    });
  }

  protected closePanel(): void {
    const id = this.selectedId();
    void this.navigate(null).then(() => {
      this.afterRender(() => {
        if (id === null || !this.list()?.focus(id)) {
          this.mapRegion()?.nativeElement.focus();
        }
      });
    });
  }

  private select(id: number, then: () => void): void {
    void this.navigate(id).then(() => {
      this.afterRender(then);
    });
  }

  private navigate(animal: number | null): Promise<boolean> {
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { animal },
      replaceUrl: true,
    });
  }

  private afterRender(action: () => void): void {
    afterNextRender(action, { injector: this.injector });
  }
}
