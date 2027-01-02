import { HttpClient, httpResource, HttpResourceRef } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export const LIVESTOCK_TYPES = ['Cattle', 'Sheep'] as const;
export const COLLAR_STATUSES = ['Online', 'Offline', 'AwaitingFirstSignal', 'Unassigned'] as const;
export const ALERT_STATES = ['Active', 'None'] as const;
export const LIVESTOCK_SORTS = [
  'identifier',
  '-identifier',
  'name',
  '-name',
  'paddock',
  '-paddock',
] as const;
export const PAGE_SIZES = [10, 25, 50, 100] as const;

export type LivestockType = (typeof LIVESTOCK_TYPES)[number];
export type CollarStatus = (typeof COLLAR_STATUSES)[number];
export type AlertState = (typeof ALERT_STATES)[number];
export type LivestockSort = (typeof LIVESTOCK_SORTS)[number];

/** Parameters of `GET /api/v1/livestock`. An empty string or null means "not filtered". */
export interface LivestockQuery {
  readonly search: string;
  readonly paddockId: number | null;
  readonly type: LivestockType | '';
  readonly collarStatus: CollarStatus | '';
  readonly alertState: AlertState | '';
  readonly sort: LivestockSort;
  readonly page: number;
  readonly pageSize: number;
}

export interface LivestockListItem {
  readonly id: number;
  readonly identifier: string;
  readonly name: string | null;
  readonly type: LivestockType;
  readonly paddockId: number | null;
  readonly paddockName: string | null;
  readonly collarIdentifier: string | null;
  readonly collarStatus: CollarStatus;
  /** Unresolved alerts about the animal itself, not about its collar. */
  readonly activeAlertCount: number;
  /** Sent back to move this animal or take it out, so that a stale request is refused. */
  readonly paddockAssignmentId: number | null;
}

export interface LivestockList {
  readonly items: readonly LivestockListItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export type AlertType = 'BoundaryBreach' | 'LowBattery' | 'Offline';

/** `GET /api/v1/livestock/{id}`. A missing relationship or value is null. */
export interface LivestockDetail {
  readonly id: number;
  readonly identifier: string;
  readonly name: string | null;
  readonly type: LivestockType;
  readonly archivedAt: string | null;
  /** Sent back with an update, so that a stale one is refused. */
  readonly version: number;
  /** The farm's IANA timezone. */
  readonly timeZone: string;
  readonly paddock: {
    readonly id: number;
    readonly name: string;
    /** The current assignment. */
    readonly assignmentId: number;
  } | null;
  readonly collar: {
    readonly id: number;
    readonly identifier: string;
    readonly status: Exclude<CollarStatus, 'Unassigned'>;
    readonly batteryPercent: number | null;
    readonly lastReceivedAt: string | null;
    /** Sent back to end or replace this assignment and no later one. */
    readonly assignmentId: number;
    readonly label: string | null;
  } | null;
  readonly lastLocation: {
    readonly latitude: number;
    readonly longitude: number;
    readonly recordedAt: string;
    readonly isStale: boolean;
  } | null;
  /** Unresolved alerts about the animal itself, newest first. */
  readonly activeAlerts: readonly {
    readonly id: number;
    readonly type: AlertType;
    readonly raisedAt: string;
    readonly acknowledgedAt: string | null;
  }[];
}

/** The body of `POST /api/v1/livestock`. */
export interface NewLivestock {
  readonly identifier: string;
  readonly type: LivestockType;
  readonly name: string | null;
}

/** The body of `PUT /api/v1/livestock/{id}`. */
export interface LivestockChange {
  readonly type: LivestockType;
  readonly name: string | null;
  readonly version: number;
}

/**
 * The body of `POST /api/v1/livestock/{id}/archive`: what the user was shown when they confirmed.
 * Null says that the animal had none, so the server refuses if that is no longer true.
 */
export interface LivestockArchive {
  readonly version: number;
  readonly expectedAssignmentId: number | null;
  readonly expectedPaddockId: number | null;
}

/** What archiving answers with. Repeating it answers with the first time. */
export interface ArchivedLivestock {
  readonly id: number;
  readonly archivedAt: string;
}

/** What a write answers with. */
export interface LivestockRecord {
  readonly id: number;
  readonly identifier: string;
  readonly name: string | null;
  readonly type: LivestockType;
  readonly version: number;
}

@Injectable({ providedIn: 'root' })
export class LivestockApi {
  private readonly http = inject(HttpClient);

  /** Unsubscribing cancels the request. */
  list(query: LivestockQuery): Observable<LivestockList> {
    const params = Object.fromEntries(
      Object.entries(query).filter(([, value]) => value !== '' && value !== null),
    ) as Record<string, string | number>;
    return this.http.get<LivestockList>('/api/v1/livestock', { params });
  }

  /** Sent once: a write is never repeated without the user asking. */
  register(animal: NewLivestock): Observable<LivestockRecord> {
    return this.http.post<LivestockRecord>('/api/v1/livestock', animal);
  }

  /** Sent once, as for `register`. */
  update(id: number, change: LivestockChange): Observable<LivestockRecord> {
    return this.http.put<LivestockRecord>(`/api/v1/livestock/${id.toString()}`, change);
  }

  /** Sent once, as for `register`. */
  archive(id: number, confirmed: LivestockArchive): Observable<ArchivedLivestock> {
    return this.http.post<ArchivedLivestock>(
      `/api/v1/livestock/${id.toString()}/archive`,
      confirmed,
    );
  }

  /** One animal, read once. */
  detail(id: number): Observable<LivestockDetail> {
    return this.http.get<LivestockDetail>(`/api/v1/livestock/${id.toString()}`);
  }

  /**
   * One animal. A new key cancels the request for the old one and drops its value; no key, no
   * request. Call from an injection context.
   */
  detailResource(id: () => number | null): HttpResourceRef<LivestockDetail | undefined> {
    return httpResource<LivestockDetail>(() => {
      const key = id();
      return key === null ? undefined : `/api/v1/livestock/${key.toString()}`;
    });
  }
}
