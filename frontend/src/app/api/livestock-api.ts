import { HttpClient } from '@angular/common/http';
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
}

export interface LivestockList {
  readonly items: readonly LivestockListItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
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
}
