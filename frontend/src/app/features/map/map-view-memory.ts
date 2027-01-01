import { Injectable } from '@angular/core';
import type { MapView } from '../../shared/map/map-canvas';

/**
 * How the farm map was left, so that coming back from an animal finds it as it was. Only for this
 * visit: nothing is stored.
 */
@Injectable({ providedIn: 'root' })
export class MapViewMemory {
  view: MapView | null = null;
  showAnimals = true;
  showPaddocks = true;
  /** What was selected when the view was left. */
  selectedId: number | null = null;
}
