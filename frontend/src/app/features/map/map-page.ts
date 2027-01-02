import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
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
  filter,
  finalize,
  fromEvent,
  map,
  merge,
  Observable,
  of,
  Subject,
  switchMap,
  tap,
  timer,
} from 'rxjs';
import { canControlSimulator, CapabilitiesApi } from '../../api/capabilities-api';
import { coalesce } from '../../core/coalesce';
import { liveRefresh } from '../../core/live-refresh';
import { LiveUpdates } from '../../core/live-updates';
import { ConfigApi } from '../../api/config-api';
import { MapApi, MapPaddock, MapPosition, MapPositions } from '../../api/map-api';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { FarmTimePipe } from '../../shared/farm-time';
import { recordKey } from '../../shared/load-failure';
import { LocationShape } from '../../shared/map/location-shape';
import { AREA_COLOURS, MapArea, MapCanvas, MapPoint, MapView } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { AnimalList } from './animal-list';
import { applyPositions, mergeSnapshot } from './live-positions';
import { MapViewMemory } from './map-view-memory';
import { SimulatorPanel } from './simulator-panel';

/** What the address selects: an animal, a paddock or neither. */
interface Selection {
  animal?: number | null;
  paddock?: number | null;
}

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
    SimulatorPanel,
  ],
  templateUrl: './map-page.html',
  styleUrl: './map-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MapPage {
  private readonly api = inject(MapApi);
  private readonly live = inject(LiveUpdates);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly memory = inject(MapViewMemory);

  private readonly canvas = viewChild(MapCanvas);
  private readonly list = viewChild(AnimalList);
  private readonly panelHeading = viewChild<ElementRef<HTMLElement>>('panelHeading');
  private readonly mapRegion = viewChild<ElementRef<HTMLElement>>('mapRegion');

  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly simulatorControl = computed(() => canControlSimulator(this.capabilities));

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
  private readonly unknownAnnounced = new Subject<void>();

  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly selectedId = computed(() => recordKey(this.queryParams().get('animal')));
  protected readonly selected = computed<MapPosition | undefined>(() =>
    this.positions()?.items.find((animal) => animal.id === this.selectedId()),
  );

  /** Read on arrival, on Refresh and when told that something of the kind changed. */
  private readonly paddockResource = this.api.paddocksResource();
  protected readonly paddocks = computed<readonly MapPaddock[] | undefined>(() =>
    this.paddockResource.hasValue() ? this.paddockResource.value() : undefined,
  );
  protected readonly paddocksFailed = computed(() => this.paddockResource.status() === 'error');
  protected readonly areas = computed<readonly MapArea[]>(() =>
    (this.paddocks() ?? []).map((paddock) => ({
      id: paddock.id,
      name: paddock.name,
      vertices: paddock.boundary ?? [],
    })),
  );
  protected readonly areaColours = AREA_COLOURS;
  protected readonly selectedPaddockId = computed(() =>
    this.selectedId() === null ? recordKey(this.queryParams().get('paddock')) : null,
  );
  protected readonly selectedPaddock = computed(() =>
    this.paddocks()?.find((paddock) => paddock.id === this.selectedPaddockId()),
  );
  protected readonly panelOpen = computed(
    () => this.selectedId() !== null || this.selectedPaddockId() !== null,
  );

  protected readonly showPaddocks = signal(this.memory.showPaddocks);
  protected readonly showAnimals = signal(this.memory.showAnimals);
  protected readonly initialView = this.memory.view;
  protected readonly initialSelection = this.memory.selectedId;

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
    const paddock = this.selectedPaddock();
    if (paddock) {
      return `Selected paddock ${paddock.name}.`;
    }
    return selected === null ? 'Farm map loaded.' : 'The selected animal is not on the map.';
  });

  constructor() {
    liveRefresh({
      resource: this.paddockResource,
      params: () => true,
      fetch: () => this.api.paddocks(),
      kinds: ['records'],
    });
    effect(() => {
      this.memory.selectedId = this.selectedId();
    });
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

    // A poll or a press while a request is out adds nothing. A change announced meanwhile may not be
    // in the answer on its way, so it is asked for once more.
    const announced = merge(this.live.changes('records'), this.unknownAnnounced).pipe(
      map(() => true),
    );
    merge(polls.pipe(map(() => false)), this.refreshRequests.pipe(map(() => false)), announced)
      .pipe(
        filter(() => visible()),
        coalesce(
          () => this.readPositions(),
          (announced) => announced,
        ),
        takeUntilDestroyed(),
      )
      .subscribe();

    // Announced positions move their markers at once. Anything else about them is read again.
    this.live.positions$.pipe(takeUntilDestroyed()).subscribe((pushed) => {
      const held = this.positions();
      if (!held) {
        return;
      }
      const { positions, unknown } = applyPositions(held, pushed);
      this.positions.set(positions);
      if (unknown) {
        this.unknownAnnounced.next();
      }
    });
  }

  private readPositions(): Observable<unknown> {
    this.requesting.set(true);
    return this.api.positions().pipe(
      tap((positions) => {
        this.positions.set(mergeSnapshot(this.positions(), positions));
        this.failed.set(false);
      }),
      catchError(() => {
        this.failed.set(true);
        return of(null);
      }),
      finalize(() => {
        this.requesting.set(false);
        this.refreshing.set(false);
      }),
    );
  }

  protected refresh(): void {
    if (this.requesting()) {
      return;
    }
    if (!this.config.hasValue()) {
      this.config.reload();
    }
    if (!this.capabilities.hasValue()) {
      this.capabilities.reload();
    }
    this.refreshing.set(true);
    this.paddockResource.reload();
    this.refreshRequests.next();
  }

  /** After a simulator command. A request already out is enough; the next one follows. */
  protected reloadPositions(): void {
    this.refreshRequests.next();
  }

  protected resetView(): void {
    this.canvas()?.fit();
  }

  protected toggleAnimals(): void {
    this.showAnimals.update((show) => !show);
    this.memory.showAnimals = this.showAnimals();
  }

  protected togglePaddocks(): void {
    this.showPaddocks.update((show) => !show);
    this.memory.showPaddocks = this.showPaddocks();
  }

  protected reloadPaddocks(): void {
    this.paddockResource.reload();
  }

  protected rememberView(view: MapView): void {
    this.memory.view = view;
  }

  /** From a list or the keyboard, focus follows to the details. */
  protected selectFromList(id: number): void {
    this.select({ animal: id }, () => this.panelHeading()?.nativeElement.focus());
  }

  protected selectPaddockFromList(id: number): void {
    this.select({ paddock: id }, () => this.panelHeading()?.nativeElement.focus());
  }

  /** From the map, the pointer stays where it is; on a narrow screen the details come into view. */
  protected selectFromMap(id: number): void {
    this.select({ animal: id }, () => {
      this.showPanel();
    });
  }

  protected selectPaddockFromMap(id: number): void {
    this.select({ paddock: id }, () => {
      this.showPanel();
    });
  }

  protected closePanel(): void {
    const animal = this.selectedId();
    const paddock = this.selectedPaddockId();
    void this.navigate({}).then(() => {
      this.afterRender(() => {
        if (animal !== null && this.list()?.focus(animal)) {
          return;
        }
        const button = this.element.nativeElement.querySelector<HTMLElement>(
          `button[data-paddock="${String(paddock)}"]`,
        );
        (button ?? this.mapRegion()?.nativeElement)?.focus();
      });
    });
  }

  private showPanel(): void {
    const heading = this.panelHeading()?.nativeElement;
    // Not every environment that runs this can scroll.
    if (heading && 'scrollIntoView' in heading) {
      heading.scrollIntoView({ block: 'nearest' });
    }
  }

  private select(selection: Selection, then: () => void): void {
    void this.navigate(selection).then(() => {
      this.afterRender(then);
    });
  }

  private navigate({ animal = null, paddock = null }: Selection): Promise<boolean> {
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { animal, paddock },
      replaceUrl: true,
    });
  }

  private afterRender(action: () => void): void {
    afterNextRender(action, { injector: this.injector });
  }
}
