import {
  HttpInterceptorFn,
  HttpResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { of } from 'rxjs';
import { DashboardSummary } from '../api/dashboard-api';

export const SUMMARY: DashboardSummary = {
  totalLivestock: 1234,
  activeAlerts: 9,
  unacknowledgedAlerts: 4,
  alertsByType: { boundaryBreach: 2, lowBattery: 3, offline: 4 },
  deviceHealth: { totalDevices: 20, online: 15, offline: 3, lowBattery: 6, awaitingFirstSignal: 2 },
};

const answer: HttpInterceptorFn = () => of(new HttpResponse({ body: SUMMARY }));

/** Answers at once, for tests about something other than the dashboard's data. */
export const provideFakeDashboardApi = () => provideHttpClient(withInterceptors([answer]));
