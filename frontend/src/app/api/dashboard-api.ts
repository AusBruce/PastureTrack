import { httpResource, HttpResourceRef } from '@angular/common/http';
import { Injectable } from '@angular/core';

/** `GET /api/v1/dashboard`. All counts come from one snapshot. */
export interface DashboardSummary {
  readonly totalLivestock: number;
  readonly activeAlerts: number;
  readonly unacknowledgedAlerts: number;
  readonly alertsByType: {
    readonly boundaryBreach: number;
    readonly lowBattery: number;
    readonly offline: number;
  };
}

@Injectable({ providedIn: 'root' })
export class DashboardApi {
  /** Call from an injection context: the request lives as long as the caller. */
  summaryResource(): HttpResourceRef<DashboardSummary | undefined> {
    return httpResource<DashboardSummary>(() => '/api/v1/dashboard');
  }
}
