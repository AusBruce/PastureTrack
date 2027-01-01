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
  latLngBounds,
  LayerGroup,
  layerGroup,
  Map as LeafletMap,
  map as leafletMap,
  Marker,
  marker,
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

/** Where the map was looking, so that it can be put back. */
export interface MapView extends GeoPoint {
  readonly zoom: number;
}

/** Shown when there is nothing to fit: the whole of Australia. */
const NOWHERE: MapView = { latitude: -25.5, longitude: 134, zoom: 4 };
const STYLESHEET = 'leaflet-css';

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
  /** False until the data has arrived, so that the first fit is to real data. */
  readonly ready = input(true);
  /** Where to look first. Without one the map fits what it is given. */
  readonly initialView = input<MapView | null>(null);

  readonly picked = output<number>();
  readonly viewChanged = output<MapView>();
  /** True when some of the background could not be loaded. */
  readonly tilesFailed = output<boolean>();

  private readonly document = inject(DOCUMENT);
  private readonly host = viewChild.required<ElementRef<HTMLElement>>('host');

  /** Set once Leaflet owns the element; the effects below wait for it. */
  private readonly map = signal<LeafletMap | null>(null);
  private readonly pointLayer: LayerGroup = layerGroup();
  private readonly markers = new Map<number, { marker: Marker; point: MapPoint; icon: string }>();
  private background: TileLayer | null = null;
  private fitted = false;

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

    // The first view: where it was left, or else fitted to the first data.
    effect(() => {
      const map = this.map();
      this.points();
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

    // A selection made outside the map is brought into view.
    effect(() => {
      const map = this.map();
      const selected = this.selectedId();
      if (!map || selected === null) {
        return;
      }
      untracked(() => {
        const found = this.markers.get(selected);
        if (found && this.fitted && !map.getBounds().contains(found.marker.getLatLng())) {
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
    map.fitBounds(latLngBounds(all), { padding: [24, 24], maxZoom: 17, animate: false });
  }

  private bounds(): [number, number][] {
    return this.points().filter(isPlottable).map(toLatLng);
  }

  private create(destroyRef: DestroyRef): void {
    const map = leafletMap(this.host().nativeElement, {
      center: toLatLng(NOWHERE),
      zoom: NOWHERE.zoom,
    });
    map.attributionControl.setPrefix(false);
    this.loadStylesheet(() => map.invalidateSize());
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
