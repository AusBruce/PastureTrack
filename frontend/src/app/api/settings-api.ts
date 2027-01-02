import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface ThresholdRange {
  readonly minimum: number;
  readonly maximum: number;
  readonly default: number;
}

/** `GET /api/v1/settings/thresholds`. */
export interface Thresholds {
  readonly lowBatteryPercent: number;
  readonly offlineMinutes: number;
  readonly version: number;
  readonly lowBatteryRange: ThresholdRange;
  readonly offlineRange: ThresholdRange;
}

export type ThresholdValues = Pick<Thresholds, 'lowBatteryPercent' | 'offlineMinutes' | 'version'>;

@Injectable({ providedIn: 'root' })
export class SettingsApi {
  private readonly http = inject(HttpClient);

  thresholds(): Observable<Thresholds> {
    return this.http.get<Thresholds>('/api/v1/settings/thresholds');
  }

  save(values: ThresholdValues): Observable<Thresholds> {
    return this.http.put<Thresholds>('/api/v1/settings/thresholds', values);
  }
}
