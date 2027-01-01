import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
  untracked,
  viewChild,
  ViewEncapsulation,
} from '@angular/core';
import {
  circleMarker,
  divIcon,
  LatLng,
  latLngBounds,
  LayerGroup,
  layerGroup,
  Map as LeafletMap,
  map as leafletMap,
  Marker,
  marker,
  Polygon,
  polygon,
  polyline,
  SVG,
  tileLayer,
  TileLayer,
} from 'leaflet';
import type { MapTiles } from '../../api/config-api';
import { GeoPoint, isPlottable, toLatLng } from './geo';
import { animalIcon } from './markers';

/** One thing to plot. */
export interface MapPoint extends GeoPoint {
  readonly id: number;
  readonly stale: boolean;
  /** Shown on hover. The text alternative is outside the map. */
  readonly title: string;
}

/** A named polygon, such as a paddock. Its vertices are in drawing order. */
export interface MapArea {
  readonly id: number;
  readonly name: string;
  readonly vertices: readonly GeoPoint[];
}

/** One unbroken stretch of movement, in the order it happened. */
export interface MapTrack {
  readonly points: readonly GeoPoint[];
}

/** One corner of a shape being drawn; null until both of its coordinates are given. */
export type DraftPoint = GeoPoint | null;

/** Distinct from each other and legible over the background; each area is also labelled. */
export const AREA_COLOURS = [
  '#123d32',
  '#7a3e9d',
  '#0b5fa5',
  '#a33b20',
  '#6b5b00',
  '#9c1f5f',
  '#00676b',
  '#3f4a5a',
];

/** Where the map was looking, so that it can be put back. */
export interface MapView extends GeoPoint {
  readonly zoom: number;
}

/** Shown when there is nothing to fit: the whole of Australia. */
const NOWHERE: MapView = { latitude: -25.5, longitude: 134, zoom: 4 };
const STYLESHEET = 'leaflet-css';

/** Six decimal places, about a tenth of a metre, and longitude kept within -180 to 180. */
function rounded(at: LatLng): GeoPoint {
  const { lat, lng } = at.wrap();
  const round = (value: number) => Math.round(value * 1e6) / 1e6;
  return { latitude: round(Math.max(-90, Math.min(90, lat))), longitude: round(lng) };
}

const escapeHtml = (text: string): string =>
  text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0).toString()};`);

/**
 * The only code that touches Leaflet. It changes what differs between one set of inputs and the next,
 * so that a refresh neither rebuilds the markers nor moves the view.
 */
@Component({
  selector: 'app-map-canvas',
  template: `<div #host class="pt-map" role="region" [attr.aria-label]="label()"></div>`,
  styleUrl: './map-canvas.scss',
  encapsulation: ViewEncapsulation.None,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MapCanvas {
  readonly label = input.required<string>();
  readonly tiles = input<MapTiles | null>(null);
  readonly points = input<readonly MapPoint[]>([]);
  readonly selectedId = input<number | null>(null);
  readonly showPoints = input(true);
  readonly areas = input<readonly MapArea[]>([]);
  readonly selectedAreaId = input<number | null>(null);
  readonly showAreas = input(true);
  /** Movement to draw. Nothing joins one track to the next. */
  readonly tracks = input<readonly MapTrack[]>([]);
  /**
   * A boundary being drawn, or null when nothing is being edited. Each corner has a marker that can
   * be dragged, and a click on the map is reported.
   */
  readonly draft = input<readonly DraftPoint[] | null>(null);
  readonly draftInvalid = input(false);
  readonly draftSelected = input<number | null>(null);
  /** False until the data has arrived, so that the first fit is to real data. */
  readonly ready = input(true);
  /** Where to look first. Without one the map fits what it is given. */
  readonly initialView = input<MapView | null>(null);
  /** The selection that was already in that view, which must not move it again. */
  readonly initialSelection = input<number | null>(null);

  readonly picked = output<number>();
  readonly areaPicked = output<number>();
  readonly mapClicked = output<GeoPoint>();
  readonly cornerMoved = output<{ index: number; point: GeoPoint }>();
  readonly cornerPicked = output<number>();
  readonly viewChanged = output<MapView>();
  /** True when some of the background could not be loaded. */
  readonly tilesFailed = output<boolean>();

  private readonly document = inject(DOCUMENT);
  private readonly host = viewChild.required<ElementRef<HTMLElement>>('host');

  /** Set once Leaflet owns the element; the effects below wait for it. */
  private readonly map = signal<LeafletMap | null>(null);
  private readonly pointLayer: LayerGroup = layerGroup();
  private readonly markers = new Map<number, { marker: Marker; point: MapPoint; icon: string }>();
  private readonly areaLayer: LayerGroup = layerGroup();
  private readonly polygons = new Map<number, Polygon>();
  private readonly trackLayer: LayerGroup = layerGroup();
  private readonly draftLayer: LayerGroup = layerGroup();
  private background: TileLayer | null = null;
  private fitted = false;
  /** The selection the view has already answered to. */
  private settled: number | null = null;

  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      this.create(destroyRef);
    });

    effect(() => {
      const map = this.map();
      const tiles = this.tiles();
      if (map) {
        untracked(() => {
          this.showTiles(map, tiles);
        });
      }
    });

    effect(() => {
      const points = this.points();
      const selected = this.selectedId();
      if (this.map()) {
        untracked(() => {
          this.draw(points, selected);
        });
      }
    });

    effect(() => {
      const map = this.map();
      const show = this.showPoints();
      if (!map) {
        return;
      }
      if (show) {
        this.pointLayer.addTo(map);
      } else {
        this.pointLayer.remove();
      }
    });

    effect(() => {
      const areas = this.areas();
      if (this.map()) {
        untracked(() => {
          this.drawAreas(areas);
        });
      }
    });

    effect(() => {
      const selected = this.selectedAreaId();
      this.areas();
      if (!this.map()) {
        return;
      }
      for (const [id, shape] of this.polygons) {
        const chosen = id === selected;
        shape.setStyle({ weight: chosen ? 6 : 2.5, fillOpacity: chosen ? 0.24 : 0.07 });
        shape.getElement()?.classList.toggle('is-selected', chosen);
      }
    });

    effect(() => {
      const map = this.map();
      const show = this.showAreas();
      if (!map) {
        return;
      }
      if (show) {
        this.areaLayer.addTo(map);
      } else {
        this.areaLayer.remove();
      }
    });

    effect(() => {
      const map = this.map();
      const draft = this.draft();
      const invalid = this.draftInvalid();
      const selected = this.draftSelected();
      if (map) {
        untracked(() => {
          this.drawDraft(map, draft, invalid, selected);
        });
      }
    });

    // New tracks are a new question, so the view moves to them.
    effect(() => {
      const map = this.map();
      const tracks = this.tracks();
      if (!map) {
        return;
      }
      untracked(() => {
        this.drawTracks(map, tracks);
        if (this.fitted && tracks.length) {
          this.fit();
        }
      });
    });

    // The first view: where it was left, or else fitted to the first data.
    effect(() => {
      const map = this.map();
      this.points();
      this.areas();
      this.tracks();
      this.draft();
      if (!map || !this.ready() || this.fitted) {
        return;
      }
      this.fitted = true;
      untracked(() => {
        const view = this.initialView();
        if (view) {
          map.setView(toLatLng(view), view.zoom, { animate: false });
        } else {
          this.fit();
        }
      });
    });

    // A newly selected marker is brought into view, once. Refreshes and returning to the map leave
    // the view where its reader put it.
    effect(() => {
      const map = this.map();
      const selected = this.selectedId();
      this.points();
      if (!map) {
        return;
      }
      untracked(() => {
        if (selected === null) {
          this.settled = null;
          return;
        }
        const found = this.markers.get(selected);
        if (selected === this.settled || !found || !this.fitted) {
          return;
        }
        this.settled = selected;
        if (!map.getBounds().contains(found.marker.getLatLng())) {
          map.panTo(found.marker.getLatLng());
        }
      });
    });
  }

  /** Shows everything there is. Also what "Reset view" does. */
  fit(): void {
    const map = this.map();
    if (!map) {
      return;
    }
    const all = this.bounds();
    if (all.length === 0) {
      map.setView(toLatLng(NOWHERE), NOWHERE.zoom, { animate: false });
      return;
    }
    map.fitBounds(latLngBounds(all), { padding: [12, 12], maxZoom: 17, animate: false });
  }

  /**
   * Tracks, or a shape being edited, are what was asked about, so when there are any the view is of
   * them alone.
   */
  private bounds(): [number, number][] {
    const drawn = (this.draft() ?? []).filter((point) => point !== null);
    const moved = drawn.length ? drawn : this.tracks().flatMap((track) => track.points);
    return (moved.length ? moved : [...this.points(), ...this.areas().flatMap((a) => a.vertices)])
      .filter(isPlottable)
      .map(toLatLng);
  }

  /** The outline and one marker per corner, numbered as the fields beside the map are. */
  private drawDraft(
    map: LeafletMap,
    draft: readonly DraftPoint[] | null,
    invalid: boolean,
    selected: number | null,
  ): void {
    this.draftLayer.clearLayers().addTo(map);
    const corners = (draft ?? []).flatMap((point, index) =>
      point && isPlottable(point) ? [{ index, at: toLatLng(point) }] : [],
    );
    const style = {
      color: invalid ? '#a33b20' : '#123d32',
      weight: 3,
      dashArray: invalid ? '8 6' : undefined,
      interactive: false,
    };
    const path = corners.map((corner) => corner.at);
    const outline =
      path.length > 2
        ? polygon(path, { ...style, fillOpacity: 0.15, className: 'pt-map-draft' })
        : polyline(path, { ...style, className: 'pt-map-draft' });
    this.draftLayer.addLayer(outline);

    corners.forEach(({ index, at }, position) => {
      const handle = marker(at, {
        icon: divIcon({
          html: `<span>${(index + 1).toString()}</span>`,
          className: `pt-map-corner${index === selected ? ' is-selected' : ''}`,
          iconSize: [28, 28],
        }),
        draggable: true,
        // The numbered fields are the keyboard route to the same corners.
        keyboard: false,
        title: `Point ${(index + 1).toString()}`,
      });
      handle
        .on('click', () => {
          this.cornerPicked.emit(index);
        })
        // The outline follows the finger; the fields learn of it when it is let go.
        .on('drag', () => {
          const { lat, lng } = handle.getLatLng();
          outline.setLatLngs(path.map((p, i) => (i === position ? [lat, lng] : p)));
        })
        .on('dragend', () => {
          this.cornerMoved.emit({ index, point: rounded(handle.getLatLng()) });
        });
      this.draftLayer.addLayer(handle);
    });
  }

  private drawTracks(map: LeafletMap, tracks: readonly MapTrack[]): void {
    this.trackLayer.clearLayers().addTo(map);
    const drawn = tracks
      .map((track) => track.points.filter(isPlottable).map(toLatLng))
      .filter((points) => points.length > 0);
    for (const points of drawn) {
      this.trackLayer.addLayer(
        polyline(points, { color: '#123d32', weight: 3, className: 'pt-map-track' }),
      );
      // Where each stretch begins and ends, so that a break is seen and a lone reading is not lost.
      for (const point of [points[0], points[points.length - 1]]) {
        this.trackLayer.addLayer(
          circleMarker(point, { radius: 4, color: '#123d32', fillColor: '#fff', fillOpacity: 1 }),
        );
      }
    }
    const first = drawn[0]?.[0];
    const last = drawn.at(-1)?.at(-1);
    for (const [at, word, above] of [
      [first, 'Start', true],
      [last, 'End', false],
    ] as const) {
      if (at) {
        this.trackLayer.addLayer(
          marker(at, {
            // The two sit on opposite sides, so that a track that returns shows both.
            icon: divIcon({
              html: `<span>${word}</span>`,
              className: `pt-map-end ${above ? 'is-above' : 'is-below'}`,
              iconSize: [48, 22],
              iconAnchor: [24, above ? 30 : -8],
            }),
            keyboard: false,
            interactive: false,
          }),
        );
      }
    }
  }

  private drawAreas(areas: readonly MapArea[]): void {
    this.areaLayer.clearLayers();
    this.polygons.clear();
    areas.forEach((area, index) => {
      if (area.vertices.length < 3 || !area.vertices.every(isPlottable)) {
        return;
      }
      const colour = AREA_COLOURS[index % AREA_COLOURS.length];
      // A text node, so that a name is never read as markup.
      const label = this.document.createElement('span');
      label.textContent = area.name;
      const shape = polygon(area.vertices.map(toLatLng), {
        color: colour,
        weight: 2.5,
        fillOpacity: 0.07,
        className: 'pt-map-area',
      })
        .bindTooltip(label, { permanent: true, direction: 'center', className: 'pt-map-label' })
        .on('click', () => {
          this.areaPicked.emit(area.id);
        });
      this.polygons.set(area.id, shape);
      this.areaLayer.addLayer(shape);
    });
  }

  private create(destroyRef: DestroyRef): void {
    const map = leafletMap(this.host().nativeElement, {
      center: toLatLng(NOWHERE),
      zoom: NOWHERE.zoom,
      // Quarter steps, so that the farm fills a narrow screen instead of half of it.
      zoomSnap: 0.25,
      // Named, because Leaflet's own check for SVG fails where tests run.
      renderer: new SVG(),
    });
    map.attributionControl.setPrefix(false);
    this.loadStylesheet(() => map.invalidateSize());
    this.settled = this.initialView() ? this.initialSelection() : null;
    map.on('click', (event) => {
      if (this.draft()) {
        this.mapClicked.emit(rounded(event.latlng));
      }
    });
    map.on('moveend', () => {
      if (this.fitted) {
        const { lat, lng } = map.getCenter();
        this.viewChanged.emit({ latitude: lat, longitude: lng, zoom: map.getZoom() });
      }
    });

    // The container changes size with the window and the panels around it.
    const observer =
      typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(() => map.invalidateSize());
    observer?.observe(this.host().nativeElement);

    destroyRef.onDestroy(() => {
      observer?.disconnect();
      map.remove();
      this.markers.clear();
    });
    this.map.set(map);
  }

  /** Leaflet's stylesheet is fetched with the first map, not with the application. */
  private loadStylesheet(loaded: () => void): void {
    if (this.document.getElementById(STYLESHEET)) {
      return;
    }
    const link = this.document.createElement('link');
    link.id = STYLESHEET;
    link.rel = 'stylesheet';
    link.href = 'leaflet/leaflet.css';
    link.addEventListener('load', loaded);
    this.document.head.appendChild(link);
  }

  private showTiles(map: LeafletMap, tiles: MapTiles | null): void {
    this.background?.remove();
    this.background = null;
    this.tilesFailed.emit(false);
    if (!tiles) {
      return;
    }
    const credit = `<a href="${escapeHtml(tiles.attributionUrl)}" target="_blank" rel="noopener">${escapeHtml(tiles.attribution)}</a>`;
    let failed = false;
    this.background = tileLayer(tiles.url, { maxZoom: tiles.maxZoom, attribution: credit })
      .on('loading', () => (failed = false))
      .on('tileerror', () => {
        failed = true;
        this.tilesFailed.emit(true);
      })
      .on('load', () => {
        this.tilesFailed.emit(failed);
      })
      .addTo(map);
  }

  private draw(points: readonly MapPoint[], selected: number | null): void {
    const seen = new Set<number>();
    for (const point of points) {
      if (!isPlottable(point)) {
        continue;
      }
      seen.add(point.id);
      const isSelected = point.id === selected;
      const icon = `${String(point.stale)}/${String(isSelected)}`;
      let entry = this.markers.get(point.id);
      if (!entry) {
        const added = marker(toLatLng(point), {
          icon: animalIcon(point.stale, isSelected),
          // Hundreds of tab stops would bury the page; the list is the keyboard route.
          keyboard: false,
          title: point.title,
        }).on('click', () => {
          this.picked.emit(point.id);
        });
        this.pointLayer.addLayer(added);
        entry = { marker: added, point, icon };
        this.markers.set(point.id, entry);
      } else {
        if (entry.point.latitude !== point.latitude || entry.point.longitude !== point.longitude) {
          entry.marker.setLatLng(toLatLng(point));
        }
        if (entry.icon !== icon) {
          entry.marker.setIcon(animalIcon(point.stale, isSelected));
        }
        if (entry.point.title !== point.title) {
          entry.marker.options.title = point.title;
          entry.marker.getElement()?.setAttribute('title', point.title);
        }
        entry.point = point;
        entry.icon = icon;
      }
      entry.marker.setZIndexOffset(isSelected ? 1000 : 0);
    }
    for (const [id, entry] of this.markers) {
      if (!seen.has(id)) {
        this.pointLayer.removeLayer(entry.marker);
        this.markers.delete(id);
      }
    }
  }
}
