import { HttpClient, httpResource, HttpResourceRef } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

/** A paddock in use: one row of `GET /api/v1/paddocks`. */
export interface PaddockOption {
  readonly id: number;
  readonly name: string;
  readonly assignedAnimals: number;
}

export interface PaddockCorner {
  readonly latitude: number;
  readonly longitude: number;
}

/** `GET /api/v1/paddocks/{id}`, retired or not. */
export interface Paddock {
  readonly id: number;
  readonly name: string;
  /** The stored corners in order, or null when they cannot be read. */
  readonly boundary: readonly PaddockCorner[] | null;
  /** Sent back to change or retire it, so that a stale request is refused. */
  readonly version: number;
  readonly assignedAnimals: number;
  readonly retiredAt: string | null;
}

/** The body of `POST /api/v1/paddocks`, and with a version of `PUT /api/v1/paddocks/{id}`. */
export interface PaddockSave {
  readonly name: string;
  readonly boundary: readonly PaddockCorner[];
  readonly version?: number;
}

const url = (id: number): string => `/api/v1/paddocks/${id.toString()}`;

@Injectable({ providedIn: 'root' })
export class PaddocksApi {
  private readonly http = inject(HttpClient);

  /** Every paddock in use. Call from an injection context. */
  optionsResource(): HttpResourceRef<PaddockOption[] | undefined> {
    return httpResource<PaddockOption[]>(() => '/api/v1/paddocks');
  }

  /**
   * One paddock. A new key cancels the request for the old one; no key, no request. Call from an
   * injection context.
   */
  detailResource(id: () => number | null): HttpResourceRef<Paddock | undefined> {
    return httpResource<Paddock>(() => {
      const key = id();
      return key === null ? undefined : url(key);
    });
  }

  /** One paddock, read once. */
  detail(id: number): Observable<Paddock> {
    return this.http.get<Paddock>(url(id));
  }

  /** Sent once: a write is never repeated without the user asking. */
  create(paddock: PaddockSave): Observable<Paddock> {
    return this.http.post<Paddock>('/api/v1/paddocks', paddock);
  }

  /** Sent once, as for `create`. */
  update(id: number, paddock: PaddockSave): Observable<Paddock> {
    return this.http.put<Paddock>(url(id), paddock);
  }

  /** Takes an empty paddock out of use. Sent once, as for `create`. */
  retire(id: number, version: number): Observable<unknown> {
    return this.http.delete(url(id), { params: { version } });
  }
}
