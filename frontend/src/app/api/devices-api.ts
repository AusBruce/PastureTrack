import { HttpClient, httpResource, HttpResourceRef } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { CollarStatus } from './livestock-api';

export const DEVICE_PAGE_SIZES = [10, 25, 50, 100] as const;

/** A collar's state. Whether it is assigned is separate, so `Unassigned` is not one of these. */
export type Connectivity = Exclude<CollarStatus, 'Unassigned'>;

/** Parameters of `GET /api/v1/devices` that the list page keeps in its address. */
export interface DeviceQuery {
  readonly page: number;
  readonly pageSize: number;
}

/** The same, with the filters used to find a collar to assign. */
export interface DeviceSearch extends DeviceQuery {
  readonly search?: string;
  readonly assignment?: 'Unassigned' | 'Assigned';
}

export interface DeviceListItem {
  readonly id: number;
  readonly identifier: string;
  /** The farm's own description, or null. */
  readonly label: string | null;
  /** The animal wearing it now, or null when unassigned. */
  readonly livestock: {
    readonly id: number;
    readonly identifier: string;
    readonly name: string | null;
  } | null;
  readonly batteryPercent: number | null;
  /** Judged by the server, which holds the farm's threshold. */
  readonly isLowBattery: boolean;
  readonly connectivity: Connectivity;
  readonly lastReceivedAt: string | null;
}

export interface DeviceList {
  readonly items: readonly DeviceListItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  /** The farm's IANA timezone. */
  readonly timeZone: string;
}

/** `GET /api/v1/devices/{id}`. */
export interface DeviceDetail extends DeviceListItem {
  /** Sent back with an update, so that a stale one is refused. */
  readonly version: number;
  /** Where the collar last reported from, whoever wore it. */
  readonly lastLocation: {
    readonly latitude: number;
    readonly longitude: number;
    readonly recordedAt: string;
    /** No position is reported as current: how recent that must be is undecided. */
    readonly freshness: 'Current' | 'Stale';
  } | null;
  readonly timeZone: string;
  /** The current assignment, or null when unassigned. Sent back to end it. */
  readonly assignmentId: number | null;
}

/** The body of `POST /api/v1/devices`. */
export interface NewDevice {
  readonly identifier: string;
  readonly label: string | null;
}

/** The body of `PUT /api/v1/devices/{id}`. Health and location come only from telemetry. */
export interface DeviceChange {
  readonly label: string | null;
  readonly version: number;
}

/** What a write answers with. */
export interface DeviceRecord {
  readonly id: number;
  readonly identifier: string;
  readonly label: string | null;
  readonly version: number;
}

@Injectable({ providedIn: 'root' })
export class DevicesApi {
  private readonly http = inject(HttpClient);

  /** Unsubscribing cancels the request. */
  list(query: DeviceSearch): Observable<DeviceList> {
    const params = Object.fromEntries(
      Object.entries(query).filter(([, value]) => value !== ''),
    ) as Record<string, string | number>;
    return this.http.get<DeviceList>('/api/v1/devices', { params });
  }

  /** Sent once: a write is never repeated without the user asking. */
  register(device: NewDevice): Observable<DeviceRecord> {
    return this.http.post<DeviceRecord>('/api/v1/devices', device);
  }

  /** Sent once, as for `register`. */
  update(id: number, change: DeviceChange): Observable<DeviceRecord> {
    return this.http.put<DeviceRecord>(`/api/v1/devices/${id.toString()}`, change);
  }

  /** One collar, read once. */
  detail(id: number): Observable<DeviceDetail> {
    return this.http.get<DeviceDetail>(`/api/v1/devices/${id.toString()}`);
  }

  /**
   * One collar. A new key cancels the request for the old one and drops its value; no key, no
   * request. Call from an injection context.
   */
  detailResource(id: () => number | null): HttpResourceRef<DeviceDetail | undefined> {
    return httpResource<DeviceDetail>(() => {
      const key = id();
      return key === null ? undefined : `/api/v1/devices/${key.toString()}`;
    });
  }
}
