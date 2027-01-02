import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export const ALERT_TYPES = ['BoundaryBreach', 'LowBattery', 'Offline'] as const;
export type AlertType = (typeof ALERT_TYPES)[number];

/** `Active` is a filter only: open and acknowledged together (BR-014). */
export const ALERT_STATUS_FILTERS = ['Active', 'Open', 'Acknowledged', 'Resolved'] as const;
export type AlertStatusFilter = (typeof ALERT_STATUS_FILTERS)[number];
export type AlertStatus = Exclude<AlertStatusFilter, 'Active'>;

export const ALERT_PAGE_SIZES = [25, 50, 100] as const;

export interface AlertSubject {
  readonly kind: 'Livestock' | 'Device';
  readonly id: number;
  readonly identifier: string;
  readonly name: string | null;
}

export interface Alert {
  readonly id: number;
  readonly type: AlertType;
  readonly status: AlertStatus;
  readonly raisedAt: string;
  readonly acknowledgedAt: string | null;
  readonly resolvedAt: string | null;
  readonly subject: AlertSubject;
}

export interface AlertList {
  readonly items: readonly Alert[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly timeZone: string;
}

export interface AlertQuery {
  readonly page: number;
  readonly pageSize: number;
  readonly type: AlertType | '';
  readonly status: AlertStatusFilter | '';
}

@Injectable({ providedIn: 'root' })
export class AlertsApi {
  private readonly http = inject(HttpClient);

  /** Unsubscribing cancels the request. */
  list({ page, pageSize, type, status }: AlertQuery): Observable<AlertList> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (type) {
      params = params.set('type', type);
    }
    if (status) {
      params = params.set('status', status);
    }
    return this.http.get<AlertList>('/api/v1/alerts', { params });
  }

  /** Safe to repeat: the first acknowledgement's time is the one kept. */
  acknowledge(id: number): Observable<Alert> {
    return this.http.post<Alert>(`/api/v1/alerts/${id.toString()}/acknowledge`, {});
  }
}
