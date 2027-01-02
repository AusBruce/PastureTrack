import { httpResource, HttpResourceRef } from '@angular/common/http';
import { Injectable } from '@angular/core';

/** The background map provider, as the server is configured. */
export interface MapTiles {
  readonly url: string;
  readonly attribution: string;
  readonly attributionUrl: string;
  readonly maxZoom: number;
}

/** `GET /api/v1/config`. */
export interface AppSettings {
  readonly tiles: MapTiles | null;
  /** How often an open map asks for positions again. */
  readonly refreshSeconds: number;
  /** How often other open views read again, in case a notice was missed. */
  readonly reconcileSeconds: number;
}

@Injectable({ providedIn: 'root' })
export class ConfigApi {
  /** Call from an injection context. */
  resource(): HttpResourceRef<AppSettings | undefined> {
    return httpResource<AppSettings>(() => '/api/v1/config');
  }
}
