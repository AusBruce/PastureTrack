import { HttpClient, httpResource, HttpResourceRef } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { CollarStatus, LivestockType } from './livestock-api';

export interface MapPosition {
  readonly id: number;
  readonly identifier: string;
  readonly name: string | null;
  readonly type: LivestockType;
  readonly latitude: number;
  readonly longitude: number;
  readonly recordedAt: string;
  readonly isStale: boolean;
  readonly collarStatus: CollarStatus;
  readonly collarIdentifier: string | null;
  readonly revision: number;
}

/** `GET /api/v1/map/positions`: the herd at one instant. Archived animals are left out. */
export interface MapPositions {
  readonly dataSetId: string;
  readonly asOfRevision: number;
  readonly timeZone: string;
  readonly generatedAt: string;
  readonly freshnessMinutes: number;
  readonly activeAnimals: number;
  readonly withoutLocation: number;
  readonly items: readonly MapPosition[];
}

export interface MapPaddock {
  readonly id: number;
  readonly name: string;
  /** The stored vertices in order, or null when they cannot be drawn. */
  readonly boundary: readonly { readonly latitude: number; readonly longitude: number }[] | null;
  /** Animals assigned to it, which is not the same as where they were last seen. */
  readonly assignedAnimals: number;
}

@Injectable({ providedIn: 'root' })
export class MapApi {
  private readonly http = inject(HttpClient);

  /** Call from an injection context. */
  paddocksResource(): HttpResourceRef<MapPaddock[] | undefined> {
    return httpResource<MapPaddock[]>(() => '/api/v1/map/paddocks');
  }

  paddocks(): Observable<MapPaddock[]> {
    return this.http.get<MapPaddock[]>('/api/v1/map/paddocks');
  }

  /** Unsubscribing cancels the request. */
  positions(): Observable<MapPositions> {
    return this.http.get<MapPositions>('/api/v1/map/positions');
  }
}
